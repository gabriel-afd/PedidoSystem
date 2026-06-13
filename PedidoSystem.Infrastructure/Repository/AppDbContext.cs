using Microsoft.EntityFrameworkCore;
using PedidoSystem.Domain.Entities;

namespace PedidoSystem.Infrastructure.Persistence
{
    public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
    {
        public DbSet<Pedido> Pedidos => Set<Pedido>();
        public DbSet<PedidoItem> PedidoItens => Set<PedidoItem>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Pedido>(entity =>
            {
                entity.HasKey(p => p.Id);
                entity.Property(p => p.ClienteEmail).IsRequired().HasMaxLength(255);
                entity.Property(p => p.ValorTotal).HasColumnType("decimal(18,2)");
                entity.Property(p => p.Status).HasConversion<string>().HasMaxLength(30);

                entity.HasMany(p => p.Itens)
                    .WithOne()
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PedidoItem>(entity =>
            {
                entity.HasKey(i => i.Id);
                entity.Property(i => i.NomeProduto).IsRequired().HasMaxLength(200);
                entity.Property(i => i.PrecoUnitario).HasColumnType("decimal(18,2)");
            });
        }
    }
}
