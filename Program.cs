using System.Text.Json;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.WriteIndented = true;
});
var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

var dataDir = AppContext.BaseDirectory;
var ordersPath = Path.Combine(dataDir, "orders.json");
var categoriesPath = Path.Combine(dataDir, "categories.json");

List<Order> ReadOrders() => Read<List<Order>>(ordersPath);
List<string> ReadCategories() => Read<List<string>>(categoriesPath);
T Read<T>(string path) where T : new()
{
    try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? new T() : new T(); }
    catch { return new T(); }
}
void Save<T>(string path, T value) => File.WriteAllText(path, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));

app.MapGet("/api/orders", () => Results.Ok(ReadOrders()));
app.MapPost("/api/orders", (OrderInput input) =>
{
    var orders = ReadOrders();
    var order = new Order {
        Id = Guid.NewGuid().ToString("N"), Customer = input.Customer.Trim(),
        Title = input.Title.Trim(), Category = input.Category ?? "",
        Price = input.Price, Deadline = input.Deadline ?? "",
        Description = input.Description ?? "", Status = "Новый",
        CreatedAt = DateTime.Now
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
    var orders = ReadOrders(); var order = orders.FirstOrDefault(x => x.Id == id);
    if (order is null) return Results.NotFound();
    if (input.Status == "Активный" && order.Status != "Активный")
    { order.StartedAt = DateTime.Now; order.ElapsedSeconds = 0; }
    if (input.Status == "Завершённый" && order.Status == "Активный" && order.StartedAt.HasValue)
    { order.ElapsedSeconds += (long)(DateTime.Now - order.StartedAt.Value).TotalSeconds; order.StartedAt = null; }
    if (input.Status == "Отклонённый") order.StartedAt = null;
    order.Status = input.Status;
    Save(ordersPath, orders); return Results.Ok(order);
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

app.Run("http://localhost:5080");

record OrderInput(string Customer, string Title, string? Category, decimal Price, string? Deadline, string? Description);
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
}
