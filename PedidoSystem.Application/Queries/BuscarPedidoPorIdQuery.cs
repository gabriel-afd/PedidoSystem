using MediatR;
using PedidoSystem.Application.DTOs;

namespace PedidoSystem.Application.Queries
{
    public class BuscarPedidoPorIdQuery : IRequest<PedidoDto>
    {
        public Guid PedidoId { get; init; }
        public BuscarPedidoPorIdQuery(Guid pedidoId)
        {
            PedidoId = pedidoId;
        }
        
    }
}
