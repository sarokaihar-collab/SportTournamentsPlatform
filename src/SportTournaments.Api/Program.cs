using Microsoft.AspNetCore.Authentication.JwtBearer;
using SportTournaments.Api.Authentication;
using SportTournaments.Api.BackgroundServices;
using SportTournaments.Api.Configuration;
using SportTournaments.Api.ExceptionHandling;
using SportTournaments.Application;
using SportTournaments.Application.Services.Authentication;
using SportTournaments.Infrastructure;
using SportTournaments.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplicationSettings(builder.Configuration);

builder.Services.AddHostedService<RedisOutboxBackgroundService>();
builder.Services.AddHostedService<RabbitMqOutboxBackgroundService>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, KeycloakCurrentUserService>();

builder.Services.AddControllers(options =>
{
    options.ValidateComplexTypesIfChildValidationFails = true;
});

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddGrpc();

var authenticationSection = builder.Configuration.GetSection("Authentication");
var authority = authenticationSection["Authority"] ?? throw new InvalidOperationException("Authentication:Authority is not configured.");
var audience = authenticationSection["Audience"] ?? throw new InvalidOperationException( "Authentication:Audience is not configured.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = authority;
        options.Audience = audience;

        // Local Keycloak uses HTTP.
        // In other environments HTTPS metadata is required.
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("ChatServiceOnly", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("azp", "sports-tournament-chat-service");
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// Development tools
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.MapGrpcService<TournamentGrpcService>().RequireAuthorization("ChatServiceOnly");

app.MapGet(
    "/health/database",
    async (PlatformDbContext db, CancellationToken cancellationToken) =>
    {
        var canConnect = await db.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false);

        return canConnect ? Results.Ok(new
            {
                status = "Healthy",
                database = "Connected"
            })
            : Results.Problem(title: "Database is unavailable", statusCode: StatusCodes.Status503ServiceUnavailable);
    });

await app.RunAsync().ConfigureAwait(false);

public partial class Program { }
