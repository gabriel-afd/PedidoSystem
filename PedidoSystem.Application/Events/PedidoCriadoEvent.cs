namespace PedidoSystem.Application.Events
{
    public class PedidoCriadoEvent
    {
        public PedidoCriadoEvent(Guid pedidoId, string clienteEmail, decimal valorTotal, DateTime criadoEm)
        {
            PedidoId = pedidoId;
            ClienteEmail = clienteEmail;
            ValorTotal = valorTotal;
            CriadoEm = criadoEm;
        }

        public Guid PedidoId { get; set; }
        public string ClienteEmail { get; set; } = null!;
        public decimal ValorTotal { get; set; }
        public DateTime CriadoEm { get; set; }
    }
}