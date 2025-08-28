using Microsoft.EntityFrameworkCore;

namespace InventoryService;

public class Product {
    public Guid Id { get; set; }
    public string Sku { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string Description { get; set; } = default!;
    public decimal Price { get; set; }
    public int Stock { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class InventoryDb : DbContext {
    public InventoryDb(DbContextOptions<InventoryDb> opts) : base(opts) { }
    public DbSet<Product> Products => Set<Product>();
    protected override void OnModelCreating(ModelBuilder b) {
        b.Entity<Product>().HasIndex(x => x.Sku).IsUnique();
        b.Entity<Product>().Property(p => p.Price).HasColumnType("decimal(18,2)");
    }
}
