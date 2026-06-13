using PedidoSystem.Application.DTOs;
using PedidoSystem.Application.Queries;

namespace PedidoSystem.Application.Interfaces
{
    public interface IPedidoReadRepository
    {
        Task<PedidoDto?> BuscarPorIdAsync(Guid id, CancellationToken ct = default);
        Task<IEnumerable<PedidoDto>> ListarTodosAsync(CancellationToken ct = default);
    }
}
