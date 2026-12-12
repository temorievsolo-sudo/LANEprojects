
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.PropertyNameCaseInsensitive = true;
    options.SerializerOptions.WriteIndented = true;
});

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

var writeLock = new SemaphoreSlim(1, 1);

app.Use(async (context, next) =>
{
    var method = context.Request.Method;

    if (method == "POST" || method == "PUT" || method == "DELETE")
    {
        await writeLock.WaitAsync();

        try
        {
            await next();
        }
        finally
        {
            writeLock.Release();
        }
    }
    else
    {
        await next();
    }
});

var dataDir = app.Environment.ContentRootPath;
Directory.CreateDirectory(dataDir);

var ordersPath = Path.Combine(dataDir, "orders.json");
var categoriesPath = Path.Combine(dataDir, "categories.json");

var owner = Environment.GetEnvironmentVariable("GH_OWNER");
var repo = Environment.GetEnvironmentVariable("GH_REPO");
var branch = Environment.GetEnvironmentVariable("GH_BRANCH") ?? "main";
var token = Environment.GetEnvironmentVariable("GH_TOKEN");

var useGitHub = !string.IsNullOrWhiteSpace(token);

if (useGitHub &&
    (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo)))
{
    throw new Exception("Не заданы GH_OWNER или GH_REPO.");
}

var jsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    WriteIndented = true
};

using var http = new HttpClient();

http.DefaultRequestHeaders.UserAgent.ParseAdd("LANEprojects-App");
http.DefaultRequestHeaders.Accept.Add(
    new MediaTypeWithQualityHeaderValue("application/vnd.github+json")
);

if (useGitHub)
{
    http.DefaultRequestHeaders.Authorization =
        new AuthenticationHeaderValue("Bearer", token);
}

string GitHubFileUrl(string path)
{
    return $"https://api.github.com/repos/{owner}/{repo}/contents/{path}";
}

async Task<(string? Content, string? Sha)> ReadGitHubFile(string path)
{
    using var response = await http.GetAsync(
        GitHubFileUrl(path) + "?ref=" + Uri.EscapeDataString(branch)
    );

    if (response.StatusCode == HttpStatusCode.NotFound)
        return (null, null);

    var responseText = await response.Content.ReadAsStringAsync();

    if (!response.IsSuccessStatusCode)
        throw new Exception($"GitHub: {response.StatusCode}: {responseText}");

    using var document = JsonDocument.Parse(responseText);

    var content = document.RootElement.GetProperty("content").GetString() ?? "";
    var sha = document.RootElement.GetProperty("sha").GetString();

    content = content.Replace("\n", "").Replace("\r", "");

    var decoded = Encoding.UTF8.GetString(
        Convert.FromBase64String(content)
    );

    return (decoded, sha);
}

async Task SaveGitHubFile(string path, string content, string message)
{
    for (var attempt = 1; attempt <= 5; attempt++)
    {
        var current = await ReadGitHubFile(path);

        var payload = new Dictionary<string, object?>
        {
            ["message"] = message,
            ["content"] = Convert.ToBase64String(
                Encoding.UTF8.GetBytes(content)
            ),
            ["branch"] = branch
        };

        if (!string.IsNullOrWhiteSpace(current.Sha))
            payload["sha"] = current.Sha;

        var json = JsonSerializer.Serialize(payload);

        using var response = await http.PutAsync(
            GitHubFileUrl(path),
            new StringContent(json, Encoding.UTF8, "application/json")
        );

        var responseText = await response.Content.ReadAsStringAsync();

        if (response.IsSuccessStatusCode)
            return;

        if (response.StatusCode == HttpStatusCode.Conflict && attempt < 5)
        {
            await Task.Delay(300 * attempt);
            continue;
        }

        throw new Exception(
            $"GitHub: {response.StatusCode}: {responseText}"
        );
    }

    throw new Exception("Не удалось сохранить файл в GitHub после 5 попыток.");
}


async Task<string> ReadDataFile(string path)
{
    if (useGitHub)
    {
        var fileName = Path.GetFileName(path);
        var result = await ReadGitHubFile(fileName);

        return result.Content ?? "[]";
    }

    return File.Exists(path)
        ? await File.ReadAllTextAsync(path)
        : "[]";
}


async Task SaveDataFile(string path, string content, string message)
{
    if (useGitHub)
    {
        var fileName = Path.GetFileName(path);
        await SaveGitHubFile(fileName, content, message);
    }
    else
    {
        await File.WriteAllTextAsync(path, content);
    }
}

async Task<List<string>> ReadCategories()
{
    var content = await ReadDataFile(categoriesPath);

    using var document = JsonDocument.Parse(content);

    var result = new List<string>();

    if (document.RootElement.ValueKind != JsonValueKind.Array)
        return result;

    foreach (var item in document.RootElement.EnumerateArray())
    {
        string? name = null;

        if (item.ValueKind == JsonValueKind.String)
        {
            name = item.GetString();
        }
        else if (item.ValueKind == JsonValueKind.Object &&
                 item.TryGetProperty("name", out var property))
        {
            name = property.GetString();
        }

        if (!string.IsNullOrWhiteSpace(name) &&
            !result.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            result.Add(name);
        }
    }

    return result;
}

async Task<List<Order>> ReadOrders()
{
    var content = await ReadDataFile(ordersPath);

    using var document = JsonDocument.Parse(content);

    var result = new List<Order>();

    if (document.RootElement.ValueKind != JsonValueKind.Array)
        return result;

    foreach (var item in document.RootElement.EnumerateArray())
    {
        var order = JsonSerializer.Deserialize<Order>(
            item.GetRawText(),
            jsonOptions
        ) ?? new Order();

        if (item.ValueKind == JsonValueKind.Object)
        {
            if (item.TryGetProperty("budget", out var budget) &&
                order.Price == 0 &&
                budget.TryGetDecimal(out var budgetValue))
            {
                order.Price = budgetValue;
            }
        }

        if (string.IsNullOrWhiteSpace(order.Id))
            order.Id = Guid.NewGuid().ToString("N");

        if (string.IsNullOrWhiteSpace(order.Customer))
            order.Customer = "Не указан";

        order.History ??= new List<OrderHistory>();

        if (order.CreatedAt == default)
            order.CreatedAt = DateTime.Now;

        result.Add(order);
    }

    return result;
}

async Task SaveOrders(List<Order> orders)
{
    var content = JsonSerializer.Serialize(orders, jsonOptions);

    await SaveDataFile(
        ordersPath,
        content,
        "Обновлены заказы LANEprojects"
    );
}

async Task SaveCategories(List<string> categories)
{
    var content = JsonSerializer.Serialize(categories, jsonOptions);

    await SaveDataFile(
        categoriesPath,
        content,
        "Обновлены категории LANEprojects"
    );
}

// ЗАКАЗЫ

app.MapGet("/api/orders", async () =>
{
    return Results.Ok(await ReadOrders());
});

app.MapPost("/api/orders", async (OrderInput input) =>
{
    if (string.IsNullOrWhiteSpace(input.Customer) ||
        string.IsNullOrWhiteSpace(input.Title))
    {
        return Results.BadRequest("Укажите заказчика и название заказа.");
    }

    var orders = await ReadOrders();

    var order = new Order
    {
        Id = Guid.NewGuid().ToString("N"),
        Customer = input.Customer.Trim(),
        Title = input.Title.Trim(),
        Category = input.Category ?? "",
        Price = input.Price,
        Deadline = input.Deadline ?? "",
        Description = input.Description ?? "",
        Status = "Новый",
        CreatedAt = DateTime.Now,
        History = new List<OrderHistory>
        {
            new()
            {
                Status = "Новый",
                At = DateTime.Now,
                Note = "Заказ создан"
            }
        }
    };

    orders.Insert(0, order);
    await SaveOrders(orders);

    return Results.Ok(order);
});

app.MapPut("/api/orders/{id}", async (string id, OrderInput input) =>
{
    var orders = await ReadOrders();
    var order = orders.FirstOrDefault(x => x.Id == id);

    if (order == null)
        return Results.NotFound();

    if (string.IsNullOrWhiteSpace(input.Customer) ||
        string.IsNullOrWhiteSpace(input.Title))
    {
        return Results.BadRequest("Укажите заказчика и название заказа.");
    }

    order.Customer = input.Customer.Trim();
    order.Title = input.Title.Trim();
    order.Category = input.Category ?? "";
    order.Price = input.Price;
    order.Deadline = input.Deadline ?? "";
    order.Description = input.Description ?? "";

    await SaveOrders(orders);

    return Results.Ok(order);
});

app.MapPost("/api/orders/{id}/status", async (
    string id,
    StatusInput input) =>
{
    var allowed = new[]
    {
        "Новый",
        "Активный",
        "Завершённый",
        "Отклонённый"
    };

    if (!allowed.Contains(input.Status))
        return Results.BadRequest("Недопустимый статус.");

    var orders = await ReadOrders();
    var order = orders.FirstOrDefault(x => x.Id == id);

    if (order == null)
        return Results.NotFound();

    if (input.Status == "Активный" && order.Status != "Активный")
    {
        order.StartedAt = DateTime.Now;
        order.ElapsedSeconds = 0;
    }

    if (input.Status == "Завершённый" &&
        order.Status == "Активный" &&
        order.StartedAt.HasValue)
    {
        order.ElapsedSeconds +=
            (long)(DateTime.Now - order.StartedAt.Value).TotalSeconds;

        order.StartedAt = null;
    }

    if (input.Status == "Отклонённый")
        order.StartedAt = null;

    order.Status = input.Status;
    order.History ??= new List<OrderHistory>();

    order.History.Add(new OrderHistory
    {
        Status = input.Status,
        At = DateTime.Now,
        Note = "Статус заказа изменён"
    });

    await SaveOrders(orders);

    return Results.Ok(order);
});

app.MapDelete("/api/orders/{id}", async (string id) =>
{
    var orders = await ReadOrders();
    var removed = orders.RemoveAll(x => x.Id == id);

    if (removed == 0)
    {
        return Results.NotFound(new
        {
            success = false,
            message = "Заказ не найден."
        });
    }

    await SaveOrders(orders);

    return Results.NoContent();
});

// КАТЕГОРИИ

app.MapGet("/api/categories", async () =>
{
    return Results.Ok(await ReadCategories());
});

app.MapPost("/api/categories", async (CategoryInput input) =>
{
    var name = (input.Name ?? "").Trim();

    if (name.Length == 0)
        return Results.BadRequest("Введите название категории.");

    var categories = await ReadCategories();

    if (!categories.Contains(name, StringComparer.OrdinalIgnoreCase))
        categories.Add(name);

    await SaveCategories(categories);

    return Results.Ok(categories);
});

app.MapDelete("/api/categories/{name}", async (string name) =>
{
    var categories = await ReadCategories();

    categories.RemoveAll(x =>
        x.Equals(name, StringComparison.OrdinalIgnoreCase));

    await SaveCategories(categories);

    return Results.Ok(categories);
});

app.Run();

// МОДЕЛИ

record OrderInput(
    string? Customer,
    string? Title,
    string? Category,
    decimal Price,
    string? Deadline,
    string? Description
);

record StatusInput(string Status);

record CategoryInput(string? Name);

class Order
{
    public string Id { get; set; } = "";
    public string Customer { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal Price { get; set; }
    public string Deadline { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = "Новый";
    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public long ElapsedSeconds { get; set; }
    public List<OrderHistory> History { get; set; } = new();
}

class OrderHistory
{
    public string Status { get; set; } = "";
    public DateTime At { get; set; }
    public string Note { get; set; } = "";
}
