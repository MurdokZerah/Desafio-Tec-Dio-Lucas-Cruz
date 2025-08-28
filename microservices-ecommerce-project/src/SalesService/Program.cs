using System.Net.Http.Json;
using System.Text.Json;
using BuildingBlocks.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SalesService;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<SalesDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Db")));
builder.Services.AddHttpClient("inventory", c => c.BaseAddress = new Uri(builder.Configuration["Services:Inventory"]!));
builder.Services.AddSingleton(sp => new Bus(builder.Configuration["Rabbit:Connection"]!));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
 .AddJwtBearer(o => {
    o.TokenValidationParameters = new() {
        ValidateIssuer = true, ValidateAudience = false, ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!))
    };
 });
builder.Services.AddAuthorization();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();
app.UseSwagger(); app.UseSwaggerUI();
app.UseAuthentication(); app.UseAuthorization();

// Create order (async saga)
app.MapPost("/api/orders", [Authorize(Roles="seller")] async (SalesDb db, Bus bus, [FromBody] CreateOrderReq req, HttpContext ctx) => {
    var order = new Order {
        Id = Guid.NewGuid(),
        CustomerId = ctx.User.Identity?.Name ?? "customer",
        Status = OrderStatus.Pending,
        Items = req.Items.Select(i => new OrderItem { Sku = i.Sku, Quantity = i.Quantity, UnitPrice = 0m }).ToList()
    };
    db.Orders.Add(order); await db.SaveChangesAsync();
    // publish request (Inventory will validate)
    bus.Publish("orders.requested", new OrderRequested(order.Id, order.CustomerId, DateTime.UtcNow,
        order.Items.Select(i => new Item(i.Sku, i.Quantity)).ToList()));
    return Results.Accepted($"/api/orders/{order.Id}", new { order.Id, order.Status });
});

app.MapGet("/api/orders/{id}", [Authorize] async (SalesDb db, Guid id) =>
    await db.Orders.Include(o => o.Items).SingleOrDefaultAsync(o => o.Id == id) is { } o ? Results.Ok(o) : Results.NotFound());

// Consumers
Task.Run(() => ConsumeStockEvents(app.Services));
app.Run();

static void ConsumeStockEvents(IServiceProvider sp) {
    using var scope = sp.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<SalesDb>();
    var bus = scope.ServiceProvider.GetRequiredService<Bus>();
    var ch = bus.Channel;
    var q = ch.QueueDeclare("sales.stock-events", true, false, false);
    ch.QueueBind(q.QueueName, "events", "stock.*");
    var consumer = new RabbitMQ.Client.Events.EventingBasicConsumer(ch);
    consumer.Received += async (_, ea) => {
        var key = ea.RoutingKey;
        if (key == "stock.reserved") {
            var evt = JsonSerializer.Deserialize<StockReserved>(ea.Body.Span)!;
            var order = await db.Orders.SingleAsync(o => o.Id == evt.OrderId);
            order.Status = OrderStatus.Confirmed;
            await db.SaveChangesAsync();
            // publish completion (Inventory will abate)
            bus.Publish("orders.completed", new OrderCompleted(order.Id, DateTime.UtcNow));
        } else if (key == "stock.rejected") {
            var evt = JsonSerializer.Deserialize<StockRejected>(ea.Body.Span)!;
            var order = await db.Orders.SingleAsync(o => o.Id == evt.OrderId);
            order.Status = OrderStatus.Rejected;
            await db.SaveChangesAsync();
        }
        ch.BasicAck(ea.DeliveryTag, false);
    };
    ch.BasicConsume(q.QueueName, false, consumer);
}

record CreateOrderReq(List<CreateItem> Items);
record CreateItem(string Sku, int Quantity);
