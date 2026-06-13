using PedidoSystem.Domain.Entities;

namespace PedidoSystem.Application.Interfaces
{
    public interface IPedidoRepository
    {
        Task AdicionarAsync(Pedido pedido, CancellationToken ct = default);
        Task<Pedido?> BuscarPorIdAsync(Guid id, CancellationToken ct = default);
    }
}
