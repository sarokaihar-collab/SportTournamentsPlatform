using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

public sealed class TestAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";
    public const string ChatServiceToken = "test-chat-service-token";
    public const string WebClientToken = "test-web-client-token";
    public const string OtherServiceToken = "test-other-service-token";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var authorizationHeader = Request.Headers.Authorization.ToString();

        if (string.IsNullOrWhiteSpace(authorizationHeader))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        if (!authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid authorization header."));
        }

        var token = authorizationHeader["Bearer ".Length..].Trim();

        var azp = token switch
        {
            ChatServiceToken => "sports-tournament-chat-service",
            WebClientToken => "sports-tournament-web",
            OtherServiceToken => "another-service",
            _ => null
        };

        if (azp is null)
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid test token."));
        }

        var claims = new[]
        {
            new Claim("azp", azp)
        };

        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
