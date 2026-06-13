namespace PedidoSystem.Application.DTOs
{
    public class PedidoDto
    {
        public Guid Id { get; set; }
        public string ClienteEmail { get; set; } = null!;
        public decimal ValorTotal { get; set; }
        public string Status { get; set; } = null!;
        public DateTime CriadoEm { get; set; }
    }
}