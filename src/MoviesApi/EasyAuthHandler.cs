using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace MoviesApi;

internal sealed class EasyAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, IConfiguration configuration, IWebHostEnvironment environment)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private sealed record Principal(string auth_typ, Entry?[] claims);
    private sealed record Entry(string typ, string val);

    internal static bool IsLocal(IWebHostEnvironment host, IConfiguration settings) =>
        host.IsDevelopment() && string.IsNullOrEmpty(settings["WEBSITE_SITE_NAME"]);

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(Authenticate());

    private AuthenticateResult Authenticate()
    {
        if (IsLocal(environment, configuration))
        {
            var developer = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Movies.Write")], "Development");
            return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(developer), Scheme.Name));
        }

        // Only App Service with Easy Auth enabled can vouch for these headers.
        if (!bool.TryParse(configuration["WEBSITE_AUTH_ENABLED"], out var enabled) || !enabled ||
            !Request.Headers.TryGetValue("X-MS-CLIENT-PRINCIPAL", out var header))
            return AuthenticateResult.NoResult();

        if (!Guid.TryParse(Request.Headers["X-MS-CLIENT-PRINCIPAL-ID"], out var id))
            return AuthenticateResult.Fail("Missing Entra object ID.");

        Principal? principal;
        try
        {
            principal = JsonSerializer.Deserialize<Principal>(Convert.FromBase64String(header.ToString()));
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return AuthenticateResult.Fail("Invalid Easy Auth principal.");
        }

        if (principal is not { auth_typ: "aad", claims: not null })
            return AuthenticateResult.Fail("Expected an Entra principal.");

        var identity = new ClaimsIdentity(Scheme.Name);
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, id.ToString()));
        identity.AddClaims(principal.claims.OfType<Entry>()
            .Where(entry => entry is { typ: "roles" or ClaimTypes.Role, val: "Movies.Read" or "Movies.Write" })
            .Select(entry => new Claim(ClaimTypes.Role, entry.val)));

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}
