using Microsoft.EntityFrameworkCore;

namespace OrderApi.Data;

public class OrderDbContext(DbContextOptions<OrderDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("orders");
            entity.HasKey(o => o.Id);

            entity.Property(o => o.OrderId).IsRequired().HasMaxLength(64);
            entity.HasIndex(o => o.OrderId).IsUnique();

            entity.Property(o => o.CustomerId).IsRequired().HasMaxLength(64);
            entity.Property(o => o.Amount).HasColumnType("decimal(18,2)");
            entity.Property(o => o.Status).IsRequired().HasMaxLength(32);
        });
    }
}
