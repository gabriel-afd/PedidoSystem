using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Retry;
using PedidoSystem.Application.Events;
using PedidoSystem.Domain.Entities;
using PedidoSystem.Domain.Exceptions;
using PedidoSystem.Infrastructure.Persistence;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace PedidoSystem.Infrastructure.Messaging
{
    // BackgroundService: servico que roda em segundo plano junto com a API.
    // Neste caso, ele fica escutando a fila do RabbitMQ enquanto a aplicacao estiver ligada.
    public class PedidoConsumer(
        IChannel channel,
        IServiceScopeFactory scopeFactory,
        ILogger<PedidoConsumer> logger) : BackgroundService
    {
        // Retry com backoff exponencial para erros transientes (banco, rede, timeout).
        // Tentativas: 1s -> 2s -> 4s. Se esgotar, a mensagem vai para a DLQ.
        private readonly ResiliencePipeline _retryPolicy = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 3,
                BackoffType = DelayBackoffType.Exponential,
                Delay = TimeSpan.FromSeconds(1),
                ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => ex is not DomainException and not JsonException)
            })
            .Build();

        // ExecuteAsync e o ponto de entrada do BackgroundService.
        // Tudo que precisa ficar rodando em loop ou aguardando eventos fica aqui.
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // QoS: limita quantas mensagens o RabbitMQ pode entregar antes do ACK.
            // prefetchCount: 1 = o consumer processa uma mensagem por vez.
            // Isso facilita estudar o fluxo, porque evita varias mensagens concorrendo ao mesmo tempo.
            await channel.BasicQosAsync(
                prefetchSize: 0,
                prefetchCount: 1,
                global: false,
                cancellationToken: stoppingToken);

            // AsyncEventingBasicConsumer: consumer assincrono do RabbitMQ.
            // Ele dispara um evento sempre que uma nova mensagem chega na fila.
            var consumer = new AsyncEventingBasicConsumer(channel);

            // Aqui ligamos o evento ReceivedAsync ao nosso metodo de processamento.
            // Toda mensagem recebida vai passar pelo ProcessarMensagemAsync.
            consumer.ReceivedAsync += ProcessarMensagemAsync;

            // BasicConsumeAsync registra este consumer na fila principal.
            // autoAck: false significa que nos vamos confirmar manualmente se a mensagem deu certo.
            // Isso e importante para estudar ACK, NACK, requeue e DLQ.
            await channel.BasicConsumeAsync(
                queue: RabbitMqSetup.FilaPrincipal,
                autoAck: false,
                consumer: consumer,
                cancellationToken: stoppingToken);

            // Mantem o BackgroundService vivo.
            // Sem isso, o metodo terminaria e o consumer pararia de escutar a fila.
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }

        // Metodo executado sempre que o RabbitMQ entrega uma mensagem da fila.
        // BasicDeliverEventArgs contem o corpo da mensagem, headers, routing key e deliveryTag.
        private async Task ProcessarMensagemAsync(object sender, BasicDeliverEventArgs ea)
        {
            // O RabbitMQ entrega a mensagem em bytes.
            // Aqui convertemos os bytes de volta para string JSON.
            var json = Encoding.UTF8.GetString(ea.Body.ToArray());

            try
            {
                // Transforma o JSON publicado pelo producer no evento de aplicacao.
                // Se o JSON estiver quebrado ou nao bater com o contrato, cai no catch JsonException.
                var evento = JsonSerializer.Deserialize<PedidoCriadoEvent>(json)
                    ?? throw new JsonException("Evento nulo");

                logger.LogInformation("Processando pedido {PedidoId}", evento.PedidoId);

                // Executa com retry automatico para erros transientes.
                // DomainException e JsonException sao excluidas da politica — vao direto para o catch.
                await _retryPolicy.ExecuteAsync(async ct => await ProcessarPedidoCriadoAsync(evento, ct), CancellationToken.None);

                // ACK: confirma para o RabbitMQ que a mensagem foi processada com sucesso.
                // Depois do ACK, a mensagem sai definitivamente da fila.
                await channel.BasicAckAsync(
                    deliveryTag: ea.DeliveryTag,
                    multiple: false);
            }
            catch (JsonException ex)
            {
                // Erro definitivo: a mensagem esta malformada.
                // Nao adianta reenfileirar porque ela continuaria falhando.
                logger.LogError(ex, "Mensagem invalida. Enviando para DLQ");

                await channel.BasicNackAsync(
                    deliveryTag: ea.DeliveryTag,
                    multiple: false,
                    requeue: false);
            }
            catch (DomainException ex)
            {
                // Erro de negocio: o pedido existe, mas alguma regra impediu o processamento.
                // Exemplos deste projeto: valor acima do limite ou item sem estoque.
                logger.LogWarning(ex, "Erro de negocio. Enviando para DLQ");

                await channel.BasicNackAsync(
                    deliveryTag: ea.DeliveryTag,
                    multiple: false,
                    requeue: false);
            }
            catch (Exception ex)
            {
                // Chegou aqui: erro transiente que persistiu apos todas as tentativas do Polly.
                // Mandar para DLQ evita o loop infinito de requeue que martelaria o sistema.
                logger.LogError(ex, "Erro transiente nao recuperado apos retries. Enviando para DLQ");

                await channel.BasicNackAsync(
                    deliveryTag: ea.DeliveryTag,
                    multiple: false,
                    requeue: false);
            }
        }

        // Metodo que representa o "trabalho real" do consumer.
        // Aqui simulamos etapas comuns em sistemas de pedido:
        // buscar pedido, validar regras, debitar estoque, enviar email e atualizar status.
        private async Task ProcessarPedidoCriadoAsync(PedidoCriadoEvent evento, CancellationToken ct = default)
        {
            // O consumer e singleton/background service.
            // AppDbContext e scoped, entao criamos um escopo manual para usar o banco corretamente.
            using var scope = scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Busca o pedido criado pela API.
            // Include(p => p.Itens) carrega os itens porque as regras usam NomeProduto e ValorTotal.
            var pedido = await dbContext.Pedidos
                .Include(p => p.Itens)
                .FirstOrDefaultAsync(p => p.Id == evento.PedidoId, ct);

            // Se o evento aponta para um pedido que nao existe, e erro de negocio/consistencia.
            // Mandar para DLQ ajuda a investigar depois.
            if (pedido is null)
                throw new DomainException($"Pedido {evento.PedidoId} nao encontrado");

            // Muda o status de Criado para Processando.
            // Essa regra esta dentro da entidade Pedido.
            pedido.IniciarProcessamento();
            await dbContext.SaveChangesAsync(ct);

            try
            {
                // Valida regras que podem impedir o processamento.
                ValidarPedidoParaProcessamento(pedido);
            }
            catch (DomainException)
            {
                // Se a regra de negocio falhar, cancelamos o pedido antes de mandar a mensagem para DLQ.
                // Assim o banco fica refletindo que aquele pedido nao foi concluido.
                pedido.Cancelar();
                await dbContext.SaveChangesAsync(ct);
                throw;
            }

            // Simulacao de integracoes externas.
            // Em um sistema real, aqui poderia chamar servico de estoque, pagamento, email etc.
            logger.LogInformation("Debitando estoque do pedido {PedidoId}", pedido.Id);
            logger.LogInformation("Enviando e-mail de confirmacao para {ClienteEmail}", pedido.ClienteEmail);

            // Se todas as etapas deram certo, o pedido e marcado como enviado.
            pedido.MarcarComoEnviado();
            await dbContext.SaveChangesAsync(ct);

            logger.LogInformation("Pedido {PedidoId} enviado com sucesso", pedido.Id);
        }

        // Regras de negocio usadas apenas para estudo do consumer.
        // A ideia e provocar cenarios diferentes para observar ACK, NACK e DLQ.
        private static void ValidarPedidoParaProcessamento(Pedido pedido)
        {
            // Regra 1: pedidos muito caros exigem analise manual.
            // Neste projeto, isso faz a mensagem ir para DLQ.
            if (pedido.ValorTotal > 10000)
                throw new DomainException("Pedidos acima de R$ 10.000,00 exigem analise manual");

            // Regra 2: se o nome do produto contem SEM_ESTOQUE, simulamos falta de estoque.
            // Esse teste facilita gerar uma falha controlada usando o arquivo .http.
            if (pedido.Itens.Any(i => i.NomeProduto.Contains("SEM_ESTOQUE", StringComparison.OrdinalIgnoreCase)))
                throw new DomainException("Pedido possui item sem estoque");
        }
    }
}
