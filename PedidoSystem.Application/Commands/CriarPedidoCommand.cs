using MediatR;
using PedidoSystem.Application.DTOs;

namespace PedidoSystem.Application.Commands
{
    // IRequest<Guid> = vai retornar o ID do pedido criado
    public class CriarPedidoCommand : IRequest<Guid>
    {
        public string ClienteEmail { get; init; }
        public List<CriarPedidoItemDto> Itens { get; init; }

        public CriarPedidoCommand(string clienteEmail, List<CriarPedidoItemDto> itens)
        {
            ClienteEmail = clienteEmail;
            Itens = itens;
        }
    }
}
