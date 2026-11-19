using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using SportTournaments.ChatService.Configuration;
using SportTournaments.ChatService.Hubs;
using SportTournaments.ChatService.Persistence.Indexes;
using SportTournaments.ChatService.Persistence.Repositories;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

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

builder.Services.AddSingleton<ChatMessageRepository>();
builder.Services.AddSingleton<ChatMessageIndexInitializer>();

builder.Services.AddSignalR();

var app = builder.Build();

var indexInitializer = app.Services.GetRequiredService<ChatMessageIndexInitializer>();
await indexInitializer.InitializeAsync();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    var mongoDatabase = app.Services.GetRequiredService<IMongoDatabase>();
    var result = await mongoDatabase.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));
    Console.WriteLine($"MongoDB ping successful: {result}");

    app.MapControllers();
    app.MapHub<ChatHub>("/hubs/chat");
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.Run();
