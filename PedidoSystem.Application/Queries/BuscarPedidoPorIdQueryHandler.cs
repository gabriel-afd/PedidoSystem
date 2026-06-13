using MediatR;
using PedidoSystem.Application.DTOs;
using PedidoSystem.Application.Interfaces;

namespace PedidoSystem.Application.Queries
{
    public class BuscarPedidoPorIdQueryHandler : IRequestHandler<BuscarPedidoPorIdQuery, PedidoDto?>
    {
        private IPedidoReadRepository readRepository;

        public BuscarPedidoPorIdQueryHandler(IPedidoReadRepository readRepository)
        {
            this.readRepository = readRepository;
        }

        public async Task<PedidoDto> Handle(BuscarPedidoPorIdQuery query, CancellationToken cancellationToken)
        {
            return await readRepository.BuscarPorIdAsync(query.PedidoId, cancellationToken);
        }
    }
}
