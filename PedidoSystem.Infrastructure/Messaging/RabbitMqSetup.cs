using RabbitMQ.Client;

namespace PedidoSystem.Infrastructure.Messaging
{
    // Responsável apenas por criar a topologia: exchanges, filas, bindings
    // Roda uma vez na inicialização da app
    public static class RabbitMqSetup
    {
        public const string ExchangePrincipal = "pedido.exchange";
        public const string FilaPrincipal = "pedido.criados";
        public const string RoutingKey = "pedido.criado";

        public const string DlxExchange = "pedido.dlx.exchange";
        public const string DlxRoutingKey = "pedido.falha";
        public const string Dlq = "pedido.dlq";

        public static async Task ConfigurarAsync(IChannel channel)
        {

            // ── EXCHANGE PRINCIPAL ──────────────────────────────────────────
            //Tipos de Exchange
            //Direct: só entrega a mensagem para fila cujo binding bate exatamente com o routingKey - Entrega por correspondência exata de texto
            //Fanout: ignora completamente a routingKey e envia a mensagem para todas as filas conectadas a essa exchange - Entrega para todo mundo que estiver conectado (ignora chaves)
            //Topic: permite o roteamente dinâmico entre routingKey e filas a partir do uso de padrões textuais na routingKey - Entrega por padrão de palavras (usa * e #)
            //Headers: ignora a routingKey e usa Headers(metadados/propriedades) que são enviados na mensagem - Entrega inspecionando os metadados do cabeçalho (ignora chaves)
            await channel.ExchangeDeclareAsync(
                exchange: ExchangePrincipal, 
                type: ExchangeType.Direct, 
                durable: true, // Não desaparece ao RabbitMQ ser reestartado
                autoDelete: false // Não desaparece quando não há consumidores
            );

            // ── DLX (Dead Letter Exchange) ──────────────────────────────────
            // É um exchange normal — o "dead letter" é comportamento de quem
            // manda para ele, não do próprio exchange.
            // Quando a fila principal rejeita uma mensagem com requeue:false,
            // o RabbitMQ a redireciona para este exchange automaticamente.
            await channel.ExchangeDeclareAsync(
                exchange: DlxExchange,
                type: ExchangeType.Direct,
                durable: true, // Não desaparece ao RabbitMQ ser reestartado
                autoDelete: false // Não desaparece quando não há consumidores
            );

            // ── DLQ (Dead Letter Queue) ─────────────────────────────────────
            // Fila simples, sem argumentos. Recebe as mensagens que "morreram".
            // Você pode monitorar, alertar, replay manual ou apenas auditar aqui.
            await channel.QueueDeclareAsync(
                queue: Dlq, 
                durable: true, // A estrutura da fila sobrevive se o servidor reiniciar.
                exclusive: false, // Outras conexões/instâncias podem usar essa fila.
                autoDelete: false, // A fila NÃO vai sumir se o sistema desconectar.
                arguments: null // Sem comportamentos especiais (como limite de tamanho ou tempo).
             );

            //Binding: Ligando a EXCHANGE a FILA a partir da routingKey
            await channel.QueueBindAsync(
                queue: Dlq, 
                exchange: DlxExchange, 
                routingKey: DlxRoutingKey
            );

            // ── FILA PRINCIPAL ──────────────────────────────────────────────
            // A Fila principal é quem faz a orquestração entre mensagens que dão certo e mensagens que dão errado
            // Se a mensagem der errado, é encaminhada para a exchage(DlxExchange) utilizando a DlxRoutingKey
            var args = new Dictionary<string, object?>
            {
                {"x-dead-letter-exchange", DlxExchange},
                { "x-dead-letter-routing-key", DlxRoutingKey}
            };

            await channel.QueueDeclareAsync(
                queue: FilaPrincipal,
                durable: true, 
                exclusive: false,
                autoDelete: false,
                arguments: args 
             );

            //Binding: Ligando a EXCHANGE a FILA a partir da routingKey (fila principal escuta o exchange principal)
            await channel.QueueBindAsync(
                queue: FilaPrincipal,
                exchange: ExchangePrincipal,
                routingKey: RoutingKey
            );
        }
    }
}
