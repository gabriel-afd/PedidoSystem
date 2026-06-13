using Microsoft.EntityFrameworkCore;
using PedidoSystem.Application.DTOs;
using PedidoSystem.Application.Interfaces;

namespace PedidoSystem.Infrastructure.Persistence
{
    public class PedidoReadRepository(AppDbContext context) : IPedidoReadRepository
    {
        public Task<PedidoDto?> BuscarPorIdAsync(Guid id, CancellationToken ct = default)
        {
            return context.Pedidos
                .AsNoTracking()
                .Where(p => p.Id == id)
                .Select(p => new PedidoDto
                {
                    Id = p.Id,
                    ClienteEmail = p.ClienteEmail,
                    ValorTotal = p.ValorTotal,
                    Status = p.Status.ToString(),
                    CriadoEm = p.CriadoEm
                })
                .FirstOrDefaultAsync(ct);
        }

        public async Task<IEnumerable<PedidoDto>> ListarTodosAsync(CancellationToken ct = default)
        {
            return await context.Pedidos
                .AsNoTracking()
                .OrderByDescending(p => p.CriadoEm)
                .Select(p => new PedidoDto
                {
                    Id = p.Id,
                    ClienteEmail = p.ClienteEmail,
                    ValorTotal = p.ValorTotal,
                    Status = p.Status.ToString(),
                    CriadoEm = p.CriadoEm
                })
                .ToListAsync(ct);
        }
    }
}
