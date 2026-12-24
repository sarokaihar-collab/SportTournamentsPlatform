using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using SportTournaments.ChatService.Configuration;

namespace SportTournaments.ChatService.Services;

public sealed class KeycloakServiceAccessTokenProvider : IServiceAccessTokenProvider, IDisposable
{
    private static readonly TimeSpan _maximumRefreshSkew = TimeSpan.FromSeconds(30);

    private readonly HttpClient _httpClient;
    private readonly ServiceAuthenticationOptions _options;
    private readonly string _tokenEndpoint;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private string? _accessToken;
    private DateTimeOffset _refreshAtUtc;

    public KeycloakServiceAccessTokenProvider(IHttpClientFactory httpClientFactory, IOptions<ServiceAuthenticationOptions> options, IConfiguration configuration)
    {
        _httpClient = httpClientFactory.CreateClient("KeycloakServiceToken");
        _options = options.Value;

        var authority = configuration["Authentication:Authority"];

        if (!Uri.TryCreate(authority, UriKind.Absolute, out var authorityUri) || (authorityUri.Scheme != Uri.UriSchemeHttp && authorityUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("Authentication:Authority must be a valid HTTP or HTTPS address.");
        }

        _tokenEndpoint = $"{authority!.TrimEnd('/')}/protocol/openid-connect/token";
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (HasValidToken())
        {
            return _accessToken!;
        }

        await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            // Another request may have refreshed the token while we were waiting.
            if (HasValidToken())
            {
                return _accessToken!;
            }

            using var content = new FormUrlEncodedContent(
            [
                new("grant_type", "client_credentials"),
                new("client_id", _options.ClientId),
                new("client_secret", _options.ClientSecret)
            ]);

            using var response = await _httpClient.PostAsync(_tokenEndpoint, content, cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Keycloak token endpoint returned HTTP {(int)response.StatusCode}.");
            }

            var tokenResponse = await response.Content.ReadFromJsonAsync<KeycloakTokenResponse>(cancellationToken: cancellationToken).ConfigureAwait(false);

            if (tokenResponse is null || string.IsNullOrWhiteSpace(tokenResponse.AccessToken) || tokenResponse.ExpiresIn <= 0)
            {
                throw new InvalidOperationException("Keycloak returned an invalid service token response.");
            }

            var now = DateTimeOffset.UtcNow;
            var expiresAt = now.AddSeconds(tokenResponse.ExpiresIn);

            var refreshSkew = TimeSpan.FromSeconds(Math.Min(_maximumRefreshSkew.TotalSeconds, Math.Max(1, tokenResponse.ExpiresIn / 10)));

            _accessToken = tokenResponse.AccessToken;
            _refreshAtUtc = expiresAt - refreshSkew;

            return _accessToken;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private bool HasValidToken()
    {
        return !string.IsNullOrWhiteSpace(_accessToken) && DateTimeOffset.UtcNow < _refreshAtUtc;
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        _refreshLock.Dispose();
    }

    private sealed class KeycloakTokenResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; init; } = string.Empty;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; init; }
    }
}
