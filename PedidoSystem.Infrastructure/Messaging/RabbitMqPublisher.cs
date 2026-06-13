using System.Text.Json;
using PedidoSystem.Application.Interfaces;
using RabbitMQ.Client;

namespace PedidoSystem.Infrastructure.Messaging
{
    public class RabbitMqPublisher(IChannel channel) : IMessagePublisher
    {

        public async Task PublicarAsync<T>(T mensagem, string routingKey, CancellationToken ct = default)
        {
            // Serializa para JSON (UTF-8 bytes) - Converte para JSON e Bytes porque o AMQP só reconhece Bytes
            var body = JsonSerializer.SerializeToUtf8Bytes(mensagem);

            //Definindo propriedades da mensagem
            var props = new BasicProperties
            {
                Persistent = true, // Mensagem não desaparece ao RabbitMQ ser reestartado
                ContentType = "application/json", // Consumidor sabe que formato original é um JSON
                MessageId = Guid.NewGuid().ToString(), // ID da Mensagem
                Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            };

            // Envio da Mensagem com BasicPublishAsync
            await channel.BasicPublishAsync(
                exchange: RabbitMqSetup.ExchangePrincipal,
                routingKey: routingKey, // Chave de roteamento na qual a EXCHANGE sabe para qual FILA enviar
                mandatory: false, // Se não houver nenhuma fila para receber, a mensagem é descartada sileciosamente
                basicProperties: props, // Metadados configurados anteriormente neste código
                body: body // Mensagem em forma de Bytes
             );
        }
    }
}
