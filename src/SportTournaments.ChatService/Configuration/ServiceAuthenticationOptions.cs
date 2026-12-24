namespace SportTournaments.ChatService.Configuration;

public sealed class ServiceAuthenticationOptions
{
    public const string SectionName = "ServiceAuthentication";

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;
}
