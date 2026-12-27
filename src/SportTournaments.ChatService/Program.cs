using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using SportTournaments.ChatService.Configuration;
using SportTournaments.ChatService.Hubs;
using SportTournaments.ChatService.Persistence.Indexes;
using SportTournaments.ChatService.Persistence.Repositories;
using SportTournaments.ChatService.Services;
using SportTournaments.Contracts.Tournaments.V1;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
var authority = builder.Configuration["Authentication:Authority"];
var audience = builder.Configuration["Authentication:Audience"];

if (string.IsNullOrWhiteSpace(authority))
{
    throw new InvalidOperationException("Authentication:Authority is not configured.");
}

if (string.IsNullOrWhiteSpace(audience))
{
    throw new InvalidOperationException("Authentication:Audience is not configured.");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = authority;
        options.Audience = audience;
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();

        // Preserve original JWT claim names, including "sub".
        options.MapInboundClaims = false;

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // Browser-based SignalR clients pass the token through the query string when using WebSockets.
                if (context.Request.Path.StartsWithSegments("/hubs/chat"))
                {
                    var accessToken = context.Request.Query["access_token"];
                    if (!string.IsNullOrEmpty(accessToken))
                    {
                        context.Token = accessToken;
                    }
                }

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services
    .AddOptions<MongoDbOptions>()
    .Bind(builder.Configuration.GetSection(MongoDbOptions.SectionName))
    .Validate(options => !string.IsNullOrWhiteSpace(options.Host), "MongoDB Host is not configured.")
    .Validate(options => options.Port is > 0 and <= 65535, "MongoDB Port is invalid.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.Database), "MongoDB Database is not configured.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.Username), "MongoDB Username is not configured.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.Password), "MongoDB Password is not configured.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.AuthenticationDatabase), "MongoDB AuthenticationDatabase is not configured.")
    .ValidateOnStart();

builder.Services.AddSingleton<IMongoDatabase>(serviceProvider =>
{
    var options = serviceProvider.GetRequiredService<IOptions<MongoDbOptions>>().Value;
    var mongoClient = serviceProvider.GetRequiredService<IMongoClient>();

    return mongoClient.GetDatabase(options.Database);
});

builder.Services.AddSingleton<IMongoClient>(serviceProvider =>
{
    var options = serviceProvider.GetRequiredService<IOptions<MongoDbOptions>>().Value;
    var settings = new MongoClientSettings
    {
        Server = new MongoServerAddress(options.Host, options.Port),
        Credential = MongoCredential.CreateCredential(options.AuthenticationDatabase, options.Username, options.Password)
    };

    return new MongoClient(settings);
});

builder.Services
    .AddOptions<ServiceAuthenticationOptions>()
    .Bind(builder.Configuration.GetSection(ServiceAuthenticationOptions.SectionName))
    .Validate(options => !string.IsNullOrWhiteSpace(options.ClientId), "ServiceAuthentication:ClientId is not configured.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.ClientSecret), "ServiceAuthentication:ClientSecret is not configured.")
    .ValidateOnStart();

builder.Services.AddHttpClient("KeycloakServiceToken");

builder.Services.AddSingleton<TournamentChatConnectionTracker>();
builder.Services.AddSingleton<TournamentChatAccessRevocationChecker>();
builder.Services.AddHostedService<TournamentChatAccessRevocationService>();
builder.Services.AddSingleton<IServiceAccessTokenProvider, KeycloakServiceAccessTokenProvider>();
builder.Services.AddSingleton<ChatMessageRepository>();
builder.Services.AddSingleton<IChatMessageWriter>(serviceProvider => serviceProvider.GetRequiredService<ChatMessageRepository>());
builder.Services.AddSingleton<IChatMessageReader>(serviceProvider => serviceProvider.GetRequiredService<ChatMessageRepository>());
builder.Services.AddSingleton<ChatMessageIndexInitializer>();

builder.Services.AddSignalR();
builder.Services.AddHostedService<TournamentChatAccessRevocationService>();

builder.Services.AddScoped<ITournamentChatAccessService, TournamentChatAccessService>();

var mainApiGrpcAddress = builder.Configuration["GrpcServices:MainApi"];

if (!Uri.TryCreate(mainApiGrpcAddress, UriKind.Absolute, out var mainApiUri) || (mainApiUri.Scheme != Uri.UriSchemeHttps && mainApiUri.Scheme != Uri.UriSchemeHttp))
{
    throw new InvalidOperationException( "GrpcServices:MainApi must be a valid HTTP or HTTPS address.");
}

builder.Services
    .AddGrpcClient<TournamentService.TournamentServiceClient>(
        options =>
        {
            options.Address = mainApiUri;
        })
    .AddCallCredentials(async (context, metadata, serviceProvider) =>
    {
        var tokenProvider = serviceProvider.GetRequiredService<IServiceAccessTokenProvider>();
        var accessToken = await tokenProvider.GetAccessTokenAsync(context.CancellationToken).ConfigureAwait(false);
        metadata.Add("Authorization", $"Bearer {accessToken}");
    });

var app = builder.Build();

var indexInitializer = app.Services.GetRequiredService<ChatMessageIndexInitializer>();
await indexInitializer.InitializeAsync().ConfigureAwait(false);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapControllers();
app.MapHub<ChatHub>("/hubs/chat");

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

await app.RunAsync().ConfigureAwait(false);
