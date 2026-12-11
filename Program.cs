
using System.Text.Json;
using System.Text.Json.Serialization;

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
var invoicesPath = Path.Combine(dataDir, "invoices.json");
var paymentsPath = Path.Combine(dataDir, "payments.json");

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
List<Invoice> ReadInvoices() => Read<Invoice>(invoicesPath);
List<Payment> ReadPayments() => Read<Payment>(paymentsPath);

Invoice CreateInvoiceForOrder(Order order, List<Invoice> invoices)
{
    var existing = invoices.FirstOrDefault(x => x.OrderId == order.Id);

    if (existing != null)
        return existing;

    var invoice = new Invoice
    {
        Id = Guid.NewGuid().ToString("N"),
        Number = $"INV-{DateTime.Now:yyyyMMdd}-{invoices.Count + 1:000}",
        OrderId = order.Id,
        Amount = order.Price,
        DueDate = DateTime.Today.AddDays(7).ToString("yyyy-MM-dd"),
        Note = $"Оплата выполненного заказа: {order.Title}",
        Status = "Ожидает оплаты",
        CreatedAt = DateTime.Now
    };

    invoices.Insert(0, invoice);
    Save(invoicesPath, invoices);

    return invoice;
}

void EnsureInvoicesForCompletedOrders()
{
    var orders = ReadOrders();
    var invoices = ReadInvoices();
    var changed = false;

    foreach (var order in orders.Where(x => x.Status == "Завершённый"))
    {
        if (invoices.Any(x => x.OrderId == order.Id))
            continue;

        var invoice = new Invoice
        {
            Id = Guid.NewGuid().ToString("N"),
            Number = $"INV-{DateTime.Now:yyyyMMdd}-{invoices.Count + 1:000}",
            OrderId = order.Id,
            Amount = order.Price,
            DueDate = DateTime.Today.AddDays(7).ToString("yyyy-MM-dd"),
            Note = $"Оплата выполненного заказа: {order.Title}",
            Status = "Ожидает оплаты",
            CreatedAt = DateTime.Now
        };

        invoices.Insert(0, invoice);
        changed = true;
    }

    if (changed)
        Save(invoicesPath, invoices);
}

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

    var previousStatus = order.Status;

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
        Note = input.Status == "Завершённый" &&
               previousStatus != "Завершённый"
            ? "Заказ завершён. Счёт сформирован автоматически."
            : "Статус заказа изменён"
    });

    Save(ordersPath, orders);

    Invoice? createdInvoice = null;

    if (input.Status == "Завершённый")
    {
        var invoices = ReadInvoices();
        var existed = invoices.Any(x => x.OrderId == order.Id);

        createdInvoice = CreateInvoiceForOrder(order, invoices);

        if (existed)
            createdInvoice = null;
    }

    return Results.Ok(new
    {
        order,
        invoice = createdInvoice
    });
});

app.MapDelete("/api/orders/{id}", (string id) =>
{
    var orders = ReadOrders();
    var removed = orders.RemoveAll(x => x.Id == id);

    if (removed == 0)
        return Results.NotFound();

    Save(ordersPath, orders);

    return Results.Ok();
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

// СЧЕТА

app.MapGet("/api/invoices", () =>
{
    EnsureInvoicesForCompletedOrders();

    return Results.Ok(ReadInvoices());
});

app.MapPost("/api/invoices", (InvoiceInput input) =>
{
    if (string.IsNullOrWhiteSpace(input.OrderId))
        return Results.BadRequest("Выберите заказ.");

    var orders = ReadOrders();

    var order = orders.FirstOrDefault(x => x.Id == input.OrderId);

    if (order == null)
        return Results.BadRequest("Выбранный заказ не найден.");

    if (input.Amount <= 0)
        return Results.BadRequest("Сумма счёта должна быть больше нуля.");

    var invoices = ReadInvoices();

    var existing = invoices.FirstOrDefault(x =>
        x.OrderId == input.OrderId);

    if (existing != null)
        return Results.Conflict(new
        {
            message = "Для этого заказа уже существует счёт.",
            invoice = existing
        });

    var invoice = new Invoice
    {
        Id = Guid.NewGuid().ToString("N"),
        Number = $"INV-{DateTime.Now:yyyyMMdd}-{invoices.Count + 1:000}",
        OrderId = input.OrderId,
        Amount = input.Amount,
        DueDate = input.DueDate ?? "",
        Note = input.Note ?? order.Title,
        Status = "Ожидает оплаты",
        CreatedAt = DateTime.Now
    };

    invoices.Insert(0, invoice);
    Save(invoicesPath, invoices);

    return Results.Ok(invoice);
});

app.MapGet("/api/invoices/{id}", (string id) =>
{
    var invoice = ReadInvoices().FirstOrDefault(x => x.Id == id);

    return invoice == null
        ? Results.NotFound()
        : Results.Ok(invoice);
});

app.MapPost("/api/invoices/{id}/payment", (string id, PaymentInput input) =>
{
    var invoices = ReadInvoices();
    var invoice = invoices.FirstOrDefault(x => x.Id == id);

    if (invoice == null)
        return Results.NotFound();

    if (invoice.Status == "Оплачен")
        return Results.BadRequest("Этот счёт уже оплачен.");

    var success = input.Success;

    invoice.Status = success ? "Оплачен" : "Ошибка оплаты";
    invoice.PaidAt = success ? DateTime.Now : null;

    var payments = ReadPayments();

    var payment = new Payment
    {
        Id = Guid.NewGuid().ToString("N"),
        InvoiceId = invoice.Id,
        InvoiceNumber = invoice.Number,
        Amount = invoice.Amount,
        Status = success ? "Успешно" : "Ошибка",
        CreatedAt = DateTime.Now,
        Message = success
            ? "Тестовая оплата успешно проведена"
            : "Тестовая оплата отклонена"
    };

    payments.Insert(0, payment);

    Save(invoicesPath, invoices);
    Save(paymentsPath, payments);

    return Results.Ok(new
    {
        invoice,
        payment
    });
});

app.MapDelete("/api/invoices/{id}", (string id) =>
{
    var invoices = ReadInvoices();
    var removed = invoices.RemoveAll(x => x.Id == id);

    if (removed == 0)
        return Results.NotFound();

    Save(invoicesPath, invoices);

    return Results.Ok();
});

// ПЛАТЕЖИ

app.MapGet("/api/payments", () =>
{
    return Results.Ok(ReadPayments());
});

// АВТОМАТИЧЕСКОЕ СОЗДАНИЕ СЧЕТОВ

EnsureInvoicesForCompletedOrders();

app.Run("http://localhost:5080");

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

record InvoiceInput(
    string OrderId,
    decimal Amount,
    string? DueDate,
    string? Note
);

record PaymentInput(bool Success);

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

class Invoice
{
    public string Id { get; set; } = "";
    public string Number { get; set; } = "";
    public string OrderId { get; set; } = "";
    public decimal Amount { get; set; }
    public string DueDate { get; set; } = "";
    public string Note { get; set; } = "";
    public string Status { get; set; } = "Ожидает оплаты";
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
}

class Payment
{
    public string Id { get; set; } = "";
    public string InvoiceId { get; set; } = "";
    public string InvoiceNumber { get; set; } = "";
    public decimal Amount { get; set; }
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string Message { get; set; } = "";
}
