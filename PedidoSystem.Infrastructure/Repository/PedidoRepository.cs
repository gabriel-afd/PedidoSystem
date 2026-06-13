using Microsoft.EntityFrameworkCore;
using PedidoSystem.Application.Interfaces;
using PedidoSystem.Domain.Entities;

namespace PedidoSystem.Infrastructure.Persistence
{
    public class PedidoRepository(AppDbContext context) : IPedidoRepository
    {
        public async Task AdicionarAsync(Pedido pedido, CancellationToken ct = default)
        {
            await context.Pedidos.AddAsync(pedido, ct);
            await context.SaveChangesAsync(ct);
        }

        public Task<Pedido?> BuscarPorIdAsync(Guid id, CancellationToken ct = default)
        {
            return context.Pedidos
                .Include(p => p.Itens)
                .FirstOrDefaultAsync(p => p.Id == id, ct);
        }
    }
}
