using PedidoSystem.Domain.Enums;
using PedidoSystem.Domain.Exceptions;

namespace PedidoSystem.Domain.Entities
{
    public class Pedido
    {
        public Guid Id { get; private set; }
        public string ClienteEmail { get; private set; } = string.Empty;
        public decimal ValorTotal { get; private set; }
        public StatusPedido Status { get; private set; }
        public DateTime CriadoEm { get; private set; }
        public List<PedidoItem> Itens { get; private set; } = new();

        private Pedido() { }

        public static Pedido Criar(string clienteEmail, List<PedidoItem> itens)
        {
            if (string.IsNullOrWhiteSpace(clienteEmail))
            {
                throw new DomainException("Email do cliente é obrigatório");
            }

            if (itens == null || itens.Count == 0)
            {
                throw new DomainException("Pedido precisa ter ao menos um item");
            }

            var pedido = new Pedido()
            {
                Id = Guid.NewGuid(),
                ClienteEmail = clienteEmail,
                Status = StatusPedido.Criado,
                CriadoEm = DateTime.UtcNow,
                Itens = itens
            };

            pedido.ValorTotal = itens.Sum(i => i.Quantidade * i.PrecoUnitario);

            return pedido;
        }

        public void Cancelar()
        {
            if (Status == StatusPedido.Enviado)
                throw new DomainException("Pedido já enviado não pode ser cancelado");

            Status = StatusPedido.Cancelado;
        }

        public void IniciarProcessamento()
        {
            if (Status != StatusPedido.Criado)
                throw new DomainException("Apenas pedidos criados podem ser processados");

            Status = StatusPedido.Processando;
        }

        public void MarcarComoEnviado()
        {
            if (Status != StatusPedido.Processando)
                throw new DomainException("Apenas pedidos em processamento podem ser enviados");

            Status = StatusPedido.Enviado;
        }
    }
}
