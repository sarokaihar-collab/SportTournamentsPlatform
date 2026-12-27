using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SportTournaments.Api.BackgroundServices;
using SportTournaments.Application.Common.Interfaces;

namespace SportTournaments.IntegrationTests.Infrastructure;

public sealed class MainApiGrpcFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(configuration =>
        {
            configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = connectionString,
                    ["ConnectionStrings:Redis"] = "localhost:6379",
                    ["RabbitMq:Host"] = "localhost",
                    ["RabbitMq:VirtualHost"] = "/",
                    ["RabbitMq:Port"] = "5672",
                    ["RabbitMq:Username"] = "guest",
                    ["RabbitMq:Password"] = "guest",
                    ["Authentication:Authority"] = "https://localhost:8080/realms/test",
                    ["Authentication:Audience"] = "sports-tournament-api"
                });
        });

        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureLogging(logging =>
        {
            logging.AddConsole();
            logging.SetMinimumLevel(LogLevel.Debug);
            logging.AddFilter("Microsoft.AspNetCore", LogLevel.Debug);
            logging.AddFilter("Grpc", LogLevel.Debug);
        });

        builder.ConfigureTestServices(services =>
        {
            services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultForbidScheme = TestAuthenticationHandler.SchemeName;
            })
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, _ => { });

            // Replace Redis cache with an in-memory implementation.
            services.RemoveAll<ICacheService>();
            services.AddSingleton<ICacheService, InMemoryCacheService>();

            // Remove application background workers and MassTransit hosted service.
            var hostedServicesToRemove = services
                .Where(descriptor =>
                    descriptor.ServiceType == typeof(IHostedService) &&
                    descriptor.ImplementationType is { } implementationType &&
                    (
                        implementationType == typeof(RedisOutboxBackgroundService) ||
                        implementationType == typeof(RabbitMqOutboxBackgroundService) ||
                        implementationType.Namespace?.StartsWith("MassTransit", StringComparison.Ordinal) == true
                    ))
                .ToArray();

            foreach (var descriptor in hostedServicesToRemove)
            {
                services.Remove(descriptor);
            }
        });
    }
}
