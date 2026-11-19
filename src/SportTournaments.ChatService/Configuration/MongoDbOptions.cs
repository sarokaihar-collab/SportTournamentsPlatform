namespace SportTournaments.ChatService.Configuration;

public sealed class MongoDbOptions
{
    public const string SectionName = "MongoDb";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; }

    public string Database { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string AuthenticationDatabase { get; set; } = string.Empty;
}