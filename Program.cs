
using System.Text.Json;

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

var dataDir = app.Environment.ContentRootPath;
Directory.CreateDirectory(dataDir);

var ordersPath = Path.Combine(dataDir, "orders.json");
var categoriesPath = Path.Combine(dataDir, "categories.json");

var jsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    WriteIndented = true
};

List<T> Read<T>(string path)
{
    try
    {
        if (!File.Exists(path))
            return new List<T>();

        return JsonSerializer.Deserialize<List<T>>(
            File.ReadAllText(path), jsonOptions
        ) ?? new List<T>();
    }
    catch
    {
        return new List<T>();
    }
}

void Save<T>(string path, List<T> value)
{
    File.WriteAllText(path, JsonSerializer.Serialize(value, jsonOptions));
}

List<Order> ReadOrders() => Read<Order>(ordersPath);
List<string> ReadCategories() => Read<string>(categoriesPath);

// ЗАКАЗЫ

app.MapGet("/api/orders", () =>
{
    return Results.Ok(ReadOrders());
});

app.MapPost("/api/orders", (OrderInput input) =>
{
    if (string.IsNullOrWhiteSpace(input.Customer) ||
        string.IsNullOrWhiteSpace(input.Title))
    {
        return Results.BadRequest("Укажите заказчика и название заказа.");
    }

    var orders = ReadOrders();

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
            new OrderHistory
            {
                Status = "Новый",
                At = DateTime.Now,
                Note = "Заказ создан"
            }
        }
    };

    orders.Insert(0, order);
    Save(ordersPath, orders);

    return Results.Ok(order);
});

app.MapPut("/api/orders/{id}", (string id, OrderInput input) =>
{
    var orders = ReadOrders();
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

    Save(ordersPath, orders);

    return Results.Ok(order);
});

app.MapPost("/api/orders/{id}/status", (string id, StatusInput input) =>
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

    var orders = ReadOrders();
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

    Save(ordersPath, orders);

    return Results.Ok(order);
});

app.MapDelete("/api/orders/{id}", (string id) =>
{
    var orders = ReadOrders();
    var removed = orders.RemoveAll(x => x.Id == id);

    if (removed == 0)
    {
        return Results.NotFound(new
        {
            success = false,
            message = "Заказ не найден."
        });
    }

    Save(ordersPath, orders);

    return Results.NoContent();
});

// КАТЕГОРИИ

app.MapGet("/api/categories", () =>
{
    return Results.Ok(ReadCategories());
});

app.MapPost("/api/categories", (CategoryInput input) =>
{
    var name = (input.Name ?? "").Trim();

    if (name.Length == 0)
        return Results.BadRequest("Введите название категории.");

    var categories = ReadCategories();

    if (!categories.Any(x =>
        x.Equals(name, StringComparison.OrdinalIgnoreCase)))
    {
        categories.Add(name);
    }

    Save(categoriesPath, categories);

    return Results.Ok(categories);
});

app.MapDelete("/api/categories/{name}", (string name) =>
{
    var categories = ReadCategories();

    categories.RemoveAll(x =>
        x.Equals(name, StringComparison.OrdinalIgnoreCase));

    Save(categoriesPath, categories);

    return Results.Ok(categories);
});

// ЗАПУСК

app.Run();

// МОДЕЛИ

record OrderInput(
    string Customer,
    string Title,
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
