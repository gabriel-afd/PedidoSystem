namespace PedidoSystem.Application.Interfaces
{
    public interface IMessagePublisher
    {
        Task PublicarAsync<T>(T mensagem, string routingKey, CancellationToken ct = default);
    }
}
