using Microsoft.Data.SqlClient;
using Microsoft.OpenApi;
using RequestGuardKit.AspNetCore;
using RequestGuardKit.Core;
using RequestGuardKit.SqlServer;

var builder = WebApplication.CreateBuilder(args);

// ─── RequestGuardKit ──────────────────────────────────────────────────────────
builder.Services.AddIdempotency(options =>
{
    options.HeaderName        = "Idempotency-Key";
    options.DefaultExpiration = TimeSpan.FromHours(24);
    options.OnConflict        = ConflictBehavior.WaitAndRetry;
});

var sqlConnectionString = builder.Configuration.GetConnectionString("SqlServer");
if (!string.IsNullOrWhiteSpace(sqlConnectionString))
{
    builder.Services.AddIdempotencySqlServer(sqlConnectionString);
}

builder.Services.AddOpenApi(options =>
{
    options.AddOperationTransformer((operation, context, cancellationToken) =>
    {
        if (string.Equals(context.Description.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "Idempotency-Key",
                In = ParameterLocation.Header,
                Required = false,
                Description = "Unique key to make the request idempotent",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }
        return Task.CompletedTask;
    });
});

var app = builder.Build();

// Ensure local SQL Server database and IdempotencyRecords table exist on startup
if (!string.IsNullOrWhiteSpace(sqlConnectionString))
{
    await EnsureDatabaseExistsAsync(sqlConnectionString);
    await SqlServerIdempotencyMigrator.EnsureSchemaAsync(sqlConnectionString);
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "RequestGuardKit SampleApi v1");
    });
}

// Register the idempotency middleware globally (applies to all POST/PUT/PATCH)
app.UseIdempotency();

// ─── Endpoints ────────────────────────────────────────────────────────────────

int _orderCounter = 0;
var orders = new List<Order>();
var ordersLock = new object();

// Guarded by global app.UseIdempotency() middleware above.
// (If you remove app.UseIdempotency(), you can instead chain .RequireIdempotency() per endpoint.)
app.MapPost("/api/orders", (CreateOrderRequest req) =>
{
    int id;
    Order order;
    lock (ordersLock)
    {
        id = ++_orderCounter;
        order = new Order(id, req.ProductId, req.Quantity, DateTimeOffset.UtcNow);
        orders.Add(order);
    }

    return Results.Created($"/api/orders/{id}", order);
})
.WithName("CreateOrder");

app.MapGet("/api/orders", () => Results.Ok(orders))
   .WithName("ListOrders");

app.MapGet("/api/orders/{id:int}", (int id) =>
{
    var order = orders.FirstOrDefault(o => o.Id == id);
    return order is null ? Results.NotFound() : Results.Ok(order);
})
.WithName("GetOrder");

app.Run();

static async Task EnsureDatabaseExistsAsync(string connectionString)
{
    var csb = new SqlConnectionStringBuilder(connectionString);
    var databaseName = csb.InitialCatalog;
    if (string.IsNullOrWhiteSpace(databaseName))
        return;

    csb.InitialCatalog = "master";
    await using var conn = new SqlConnection(csb.ConnectionString);
    await conn.OpenAsync();
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = $"IF DB_ID(@db) IS NULL CREATE DATABASE [{databaseName.Replace("]", "]]")}]";
    cmd.Parameters.AddWithValue("@db", databaseName);
    await cmd.ExecuteNonQueryAsync();
}

// ─── Models ───────────────────────────────────────────────────────────────────

record CreateOrderRequest(int ProductId, int Quantity);
record Order(int Id, int ProductId, int Quantity, DateTimeOffset CreatedAt);

// Make Program visible to WebApplicationFactory in tests
public partial class Program;
