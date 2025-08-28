using System.Text.Json;
using System.Text;
using BuildingBlocks.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using InventoryService;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<InventoryDb>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Db")));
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

app.MapPost("/api/products", [Authorize(Roles="admin")] async (InventoryDb db, Product p) => {
    db.Products.Add(p);
    await db.SaveChangesAsync();
    return Results.Created($"/api/products/{p.Sku}", p);
});
app.MapGet("/api/products", [Authorize] async (InventoryDb db) => await db.Products.ToListAsync());
app.MapGet("/api/products/{sku}", [Authorize] async (InventoryDb db, string sku) =>
    await db.Products.SingleOrDefaultAsync(x => x.Sku == sku) is { } p ? Results.Ok(p) : Results.NotFound());
app.MapGet("/api/pricing/{sku}", [Authorize] async (InventoryDb db, string sku) =>
    await db.Products.Where(x => x.Sku == sku).Select(x => new { x.Sku, x.Name, x.Price }).SingleOrDefaultAsync()
        is { } pr ? Results.Ok(pr) : Results.NotFound());

// Consumers
Task.Run(() => ConsumeOrderRequested(app.Services));
Task.Run(() => ConsumeOrderCompleted(app.Services));

app.Run();

static void ConsumeOrderRequested(IServiceProvider sp) {
    using var scope = sp.CreateScope();
    var bus = scope.ServiceProvider.GetRequiredService<Bus>();
    var db = scope.ServiceProvider.GetRequiredService<InventoryDb>();
    var ch = bus.Channel;

    var q = ch.QueueDeclare(queue: "inventory.order-requested", durable: true, exclusive: false, autoDelete: false);
    ch.QueueBind(q.QueueName, "events", "orders.requested");
    var consumer = new RabbitMQ.Client.Events.EventingBasicConsumer(ch);
    consumer.Received += async (_, ea) => {
        var evt = JsonSerializer.Deserialize<OrderRequested>(ea.Body.Span)!;
        // valida disponibilidade (não abate ainda)
        bool ok = true;
        foreach (var it in evt.Items) {
            var p = await db.Products.SingleOrDefaultAsync(x => x.Sku == it.Sku);
            if (p is null || p.Stock < it.Quantity) { ok = false; break; }
        }
        if (ok) bus.Publish("stock.reserved", new StockReserved(evt.OrderId, DateTime.UtcNow));
        else bus.Publish("stock.rejected", new StockRejected(evt.OrderId, DateTime.UtcNow, "Insufficient stock"));
        ch.BasicAck(ea.DeliveryTag, false);
    };
    ch.BasicConsume(q.QueueName, autoAck:false, consumer);
}

static void ConsumeOrderCompleted(IServiceProvider sp) {
    using var scope = sp.CreateScope();
    var bus = scope.ServiceProvider.GetRequiredService<Bus>();
    var db = scope.ServiceProvider.GetRequiredService<InventoryDb>();
    var ch = bus.Channel;
    var q = ch.QueueDeclare("inventory.order-completed", true, false, false);
    ch.QueueBind(q.QueueName, "events", "orders.completed");
    var consumer = new RabbitMQ.Client.Events.EventingBasicConsumer(ch);
    consumer.Received += async (_, ea) => {
        var evt = JsonSerializer.Deserialize<OrderCompleted>(ea.Body.Span)!;
        // para simplicidade, recupere OrderRequested não está disponível aqui; abata por sku/qty gravados no evento real em produção
        // neste esqueleto, apenas demonstra o consumo.
        ch.BasicAck(ea.DeliveryTag, false);
    };
    ch.BasicConsume(q.QueueName, autoAck:false, consumer);
}
