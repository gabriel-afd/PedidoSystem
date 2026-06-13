using MediatR;
using PedidoSystem.Application.Events;
using PedidoSystem.Application.Interfaces;
using PedidoSystem.Domain.Entities;

namespace PedidoSystem.Application.Commands
{
    public class CriarPedidoCommandHandler : IRequestHandler<CriarPedidoCommand, Guid>
    {
        private IPedidoRepository repository;
        private IMessagePublisher publisher;

        public CriarPedidoCommandHandler(IPedidoRepository repository, IMessagePublisher publisher)
        {
            this.repository = repository;
            this.publisher = publisher;
        }

        public async Task<Guid> Handle(CriarPedidoCommand command, CancellationToken cancellationToken)
        {
            // 1. Converte DTOs em Entidade para poder persistir
            var itens = command.Itens
                .Select(i => new PedidoItem(i.NomeProduto, i.Quantidade, i.PrecoUnitario))
                .ToList();

            // 2. Cria pedido via factory do domínio (validações disparam aqui)
            var pedido = Pedido.Criar(command.ClienteEmail, itens);

            // 3. Persiste no banco
            await repository.AdicionarAsync(pedido, cancellationToken);

            // 4. Publica evento no RabbitMQ (processamento assíncrono)
            //    Aqui desacoplamos: quem consome não sabe que foi o Handler que criou
            var evento = new PedidoCriadoEvent(
                pedido.Id, 
                pedido.ClienteEmail, 
                pedido.ValorTotal, 
                pedido.CriadoEm
             );
            await publisher.PublicarAsync(evento, routingKey: "pedido.criado");

            return pedido.Id;
        }
    }
}
