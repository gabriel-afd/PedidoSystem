using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PedidoSystem.Application.Interfaces;
using PedidoSystem.Infrastructure.Messaging;
using PedidoSystem.Infrastructure.Persistence;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace PedidoSystem.Infrastructure.Extensions
{
    public static class InfrastructureExtensions
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddDbContext<AppDbContext>(opts =>
                opts.UseSqlServer(configuration.GetConnectionString("Default")));

            services.AddScoped<IPedidoRepository, PedidoRepository>();
            services.AddScoped<IPedidoReadRepository, PedidoReadRepository>();

            services.AddSingleton<IConnection>(_ =>
            {
                var rabbitMqSection = configuration.GetSection("RabbitMQ");
                var factory = new ConnectionFactory
                {
                    HostName = rabbitMqSection["Host"] ?? "localhost",
                    Port = int.TryParse(rabbitMqSection["Port"], out var port) ? port : AmqpTcpEndpoint.UseDefaultPort,
                    UserName = rabbitMqSection["User"] ?? "guest",
                    Password = rabbitMqSection["Password"] ?? "guest",
                    AutomaticRecoveryEnabled = true,
                    NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
                };

                return CreateRabbitMqConnection(factory);
            });

            services.AddSingleton<IChannel>(sp =>
            {
                var conn = sp.GetRequiredService<IConnection>();
                var channelOptions = new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true);
                var channel = conn.CreateChannelAsync(channelOptions).GetAwaiter().GetResult();

                RabbitMqSetup.ConfigurarAsync(channel).GetAwaiter().GetResult();

                return channel;
            });

            services.AddSingleton<IMessagePublisher, RabbitMqPublisher>();
            services.AddHostedService<PedidoConsumer>();

            return services;
        }

        private static IConnection CreateRabbitMqConnection(ConnectionFactory factory)
        {
            const int maxAttempts = 10;
            var delay = TimeSpan.FromSeconds(3);

            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
                }
                catch (BrokerUnreachableException) when (attempt < maxAttempts)
                {
                    Thread.Sleep(delay);
                }
            }

            throw new InvalidOperationException(
                $"RabbitMQ indisponivel em {factory.HostName}:{factory.Port}. " +
                "Suba o broker antes da API: docker compose up -d rabbitmq");
        }
    }
}
