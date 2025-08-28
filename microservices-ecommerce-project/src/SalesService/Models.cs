using Microsoft.EntityFrameworkCore;

namespace SalesService;

public enum OrderStatus { Pending, Confirmed, Rejected }

public class Order {
    public Guid Id { get; set; }
    public string CustomerId { get; set; } = default!;
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class OrderItem {
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public string Sku { get; set; } = default!;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

public class SalesDb : DbContext {
    public SalesDb(DbContextOptions<SalesDb> opts) : base(opts) { }
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> Items => Set<OrderItem>();
    protected override void OnModelCreating(ModelBuilder b) {
        b.Entity<Order>().HasMany(o => o.Items).WithOne().HasForeignKey(i => i.OrderId);
        b.Entity<OrderItem>().Property(p => p.UnitPrice).HasColumnType("decimal(18,2)");
    }
}
