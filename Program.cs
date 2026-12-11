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
    try { return File.Exists(path) ? JsonSerializer.Deserialize<List<T>>(File.ReadAllText(path), jsonOptions) ?? new() : new(); }
    catch { return new(); }
}
void Save<T>(string path, List<T> value) => File.WriteAllText(path, JsonSerializer.Serialize(value, jsonOptions));
List<Order> ReadOrders() => Read<Order>(ordersPath);
List<string> ReadCategories() => Read<string>(categoriesPath);
List<Invoice> ReadInvoices() => Read<Invoice>(invoicesPath);
List<Payment> ReadPayments() => Read<Payment>(paymentsPath);

Invoice CreateInvoiceForOrder(Order order, List<Invoice> invoices)
{
    var existing = invoices.FirstOrDefault(x => x.OrderId == order.Id);
    if (existing is not null) return existing;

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

// Подхватываем ранее завершённые заказы, для которых счёт ещё не был создан.
void EnsureInvoicesForCompletedOrders()
{
    var orders = ReadOrders();
    var invoices = ReadInvoices();
    var changed = false;

    foreach (var order in orders.Where(x => x.Status == "Завершённый"))
    {
        if (invoices.Any(x => x.OrderId == order.Id)) continue;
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

    if (changed) Save(invoicesPath, invoices);
}

app.MapGet("/api/orders", () => Results.Ok(ReadOrders()));
app.MapPost("/api/orders", (OrderInput input) =>
{
    if (string.IsNullOrWhiteSpace(input.Customer) || string.IsNullOrWhiteSpace(input.Title))
        return Results.BadRequest("Укажите заказчика и название заказа.");
    var orders = ReadOrders();
    var order = new Order
    {
        Id = Guid.NewGuid().ToString("N"), Customer = input.Customer.Trim(),
        Title = input.Title.Trim(), Category = input.Category ?? "",
        Price = input.Price, Deadline = input.Deadline ?? "",
        Description = input.Description ?? "", Status = "Новый",
        CreatedAt = DateTime.Now,
        History = new() { new OrderHistory { Status = "Новый", At = DateTime.Now, Note = "Заказ создан" } }
    };
    orders.Insert(0, order); Save(ordersPath, orders);
    return Results.Ok(order);
});
app.MapPut("/api/orders/{id}", (string id, OrderInput input) =>
{
    var orders = ReadOrders(); var order = orders.FirstOrDefault(x => x.Id == id);
    if (order is null) return Results.NotFound();
    order.Customer = input.Customer.Trim(); order.Title = input.Title.Trim();
    order.Category = input.Category ?? ""; order.Price = input.Price;
    order.Deadline = input.Deadline ?? ""; order.Description = input.Description ?? "";
    Save(ordersPath, orders); return Results.Ok(order);
});
app.MapPost("/api/orders/{id}/status", (string id, StatusInput input) =>
{
    var allowed = new[] { "Новый", "Активный", "Завершённый", "Отклонённый" };
    if (!allowed.Contains(input.Status)) return Results.BadRequest("Недопустимый статус.");
    var orders = ReadOrders(); var order = orders.FirstOrDefault(x => x.Id == id);
    if (order is null) return Results.NotFound();
    if (input.Status == "Активный" && order.Status != "Активный")
    { order.StartedAt = DateTime.Now; order.ElapsedSeconds = 0; }
    if (input.Status == "Завершённый" && order.Status == "Активный" && order.StartedAt.HasValue)
    { order.ElapsedSeconds += (long)(DateTime.Now - order.StartedAt.Value).TotalSeconds; order.StartedAt = null; }
    if (input.Status == "Отклонённый") order.StartedAt = null;
    var previousStatus = order.Status;
    order.Status = input.Status;
    order.History ??= new();
    order.History.Add(new OrderHistory
    {
        Status = input.Status,
        At = DateTime.Now,
        Note = input.Status == "Завершённый" && previousStatus != "Завершённый"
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
        if (existed) createdInvoice = null;
    }

    return Results.Ok(new { order, invoice = createdInvoice });
});
app.MapDelete("/api/orders/{id}", (string id) =>
{
    var orders = ReadOrders(); var removed = orders.RemoveAll(x => x.Id == id);
    Save(ordersPath, orders);
    return removed > 0 ? Results.Ok() : Results.NotFound();
});

app.MapGet("/api/categories", () => Results.Ok(ReadCategories()));
app.MapPost("/api/categories", (CategoryInput input) =>
{
    var name = (input.Name ?? "").Trim();
    if (name.Length == 0) return Results.BadRequest("Введите название категории");
    var categories = ReadCategories();
    if (!categories.Any(x => x.Equals(name, StringComparison.OrdinalIgnoreCase))) categories.Add(name);
    Save(categoriesPath, categories); return Results.Ok(categories);
});
app.MapDelete("/api/categories/{name}", (string name) =>
{
    var categories = ReadCategories(); categories.RemoveAll(x => x.Equals(name, StringComparison.OrdinalIgnoreCase));
    Save(categoriesPath, categories); return Results.Ok(categories);
});

// Счета и имитация оплаты — реальные банковские операции не выполняются.
app.MapGet("/api/invoices", () =>
{
    EnsureInvoicesForCompletedOrders();
    return Results.Ok(ReadInvoices());
});
app.MapPost("/api/invoices", (InvoiceInput input) =>
{
    var order = ReadOrders().FirstOrDefault(x => x.Id == input.OrderId);
    if (order is null) return Results.BadRequest("Выбранный заказ не найден.");
    if (input.Amount <= 0) return Results.BadRequest("Сумма счёта должна быть больше нуля.");
    var invoices = ReadInvoices();
    var invoice = new Invoice
    {
        Id = Guid.NewGuid().ToString("N"),
        Number = $"INV-{DateTime.Now:yyyyMMdd}-{invoices.Count + 1:000}",
        OrderId = input.OrderId, Amount = input.Amount,
        DueDate = input.DueDate ?? "", Note = input.Note ?? "",
        Status = "Ожидает оплаты", CreatedAt = DateTime.Now
    };
    invoices.Insert(0, invoice); Save(invoicesPath, invoices);
    return Results.Ok(invoice);
});
app.MapPost("/api/invoices/{id}/payment", (string id, PaymentInput input) =>
{
    var invoices = ReadInvoices(); var invoice = invoices.FirstOrDefault(x => x.Id == id);
    if (invoice is null) return Results.NotFound();
    if (invoice.Status == "Оплачен") return Results.BadRequest("Этот счёт уже оплачен.");
    var success = input.Success;
    invoice.Status = success ? "Оплачен" : "Ошибка оплаты";
    invoice.PaidAt = success ? DateTime.Now : null;
    var payments = ReadPayments();
    payments.Insert(0, new Payment
    {
        Id = Guid.NewGuid().ToString("N"), InvoiceId = invoice.Id,
        InvoiceNumber = invoice.Number, Amount = invoice.Amount,
        Status = success ? "Успешно" : "Ошибка", CreatedAt = DateTime.Now,
        Message = success ? "Тестовая оплата успешно проведена" : "Тестовая оплата отклонена"
    });
    Save(invoicesPath, invoices); Save(paymentsPath, payments);
    return Results.Ok(new { invoice, payment = payments[0] });
});
app.MapDelete("/api/invoices/{id}", (string id) =>
{
    var invoices = ReadInvoices(); var removed = invoices.RemoveAll(x => x.Id == id);
    Save(invoicesPath, invoices);
    return removed > 0 ? Results.Ok() : Results.NotFound();
});
app.MapGet("/api/payments", () => Results.Ok(ReadPayments()));

// При запуске создаём счета и для заказов, завершённых в предыдущей версии приложения.
EnsureInvoicesForCompletedOrders();

app.Run("http://localhost:5080");

record OrderInput(string Customer, string Title, string? Category, decimal Price, string? Deadline, string? Description);
record StatusInput(string Status);
record CategoryInput(string? Name);
record InvoiceInput(string OrderId, decimal Amount, string? DueDate, string? Note);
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
class OrderHistory { public string Status { get; set; } = ""; public DateTime At { get; set; } public string Note { get; set; } = ""; }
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
