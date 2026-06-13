using PedidoSystem.Domain.Exceptions;

namespace PedidoSystem.Domain.Entities
{
    public class PedidoItem
    {
        public Guid Id { get; private set; } = Guid.NewGuid();
        public string NomeProduto { get; private set; }
        public int Quantidade { get; private set; }
        public decimal PrecoUnitario { get; private set; }

        public PedidoItem(string nomeProduto, int quantidade, decimal precoUnitario)
        {
            if (quantidade <= 0)
                throw new DomainException("Quantidade deve ser maior que zero");

            NomeProduto = nomeProduto;
            Quantidade = quantidade;
            PrecoUnitario = precoUnitario;
        }
    }
}
