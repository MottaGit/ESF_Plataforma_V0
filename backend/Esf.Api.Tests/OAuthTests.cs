using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Esf.Api.Common;
using Esf.Api.Data;
using Esf.Api.Domain;
using Esf.Api.Dtos;
using Esf.Api.Mcp;
using Esf.Api.Services;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Esf.Api.Tests;

/// <summary>
/// Login OAuth das IAs: registro so com endereco de volta conhecido, a tela Autorizar so para quem e de um nucleo,
/// codigo de uso unico com PKCE, token que vence e renovacao que troca os tokens. A conexao vira uma AiAccessKey e
/// o servidor MCP confere do mesmo jeito que a chave.
/// </summary>
public class OAuthTests
{
    private const string Redirect = "https://claude.ai/api/mcp/auth_callback";
    private static readonly McpOptions Settings = new() { PublicUrl = "https://api.esf.test/mcp" };
    private static readonly McpUrls Urls = McpUrls.From(Settings, null);

    private static OAuthService Service(EsfDbContext db, ICurrentUser user) => new(db, user, Options.Create(Settings));

    private static (string Verifier, string Challenge) Pkce()
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(48));
        return (verifier, WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    private static async Task<string> RegisterAsync(TwoNucleos f, string redirect = Redirect)
    {
        await using var db = f.Context(TestUser.Anonymous);
        var client = await Service(db, TestUser.Anonymous).RegisterClientAsync(new OAuthRegistrationRequest
        {
            RedirectUris = new() { redirect },
            ClientName = "Claude"
        });
        return client.ClientId;
    }

    private static OAuthDecisionRequest Request(string clientId, string challenge, bool approve = true,
        AiKeyScope scope = AiKeyScope.LeituraEscrita, string redirect = Redirect) => new()
    {
        ResponseType = "code",
        ClientId = clientId,
        RedirectUri = redirect,
        State = "estado-123",
        CodeChallenge = challenge,
        CodeChallengeMethod = "S256",
        Scope = "mcp:leitura mcp:escrita",
        Resource = Urls.Mcp,
        Approve = approve,
        GrantedScope = scope
    };

    /// <summary>A pessoa autoriza na tela; devolve o codigo que voltaria ao aplicativo.</summary>
    private static async Task<string> AuthorizeAsync(TwoNucleos f, Nucleo nucleo, string clientId, string challenge,
        AiKeyScope scope = AiKeyScope.LeituraEscrita)
    {
        await using var db = f.Context(nucleo.Admin);
        var result = await Service(db, nucleo.Admin).DecideAsync(Request(clientId, challenge, scope: scope), Urls);
        var query = QueryHelpers.ParseQuery(new Uri(result.RedirectTo).Query);
        Assert.Equal("estado-123", query["state"].ToString());
        Assert.Equal(Urls.Issuer, query["iss"].ToString());
        return query["code"].ToString();
    }

    private static async Task<OAuthTokenResponse> TokenAsync(TwoNucleos f, Dictionary<string, string> form)
    {
        await using var db = f.Context(TestUser.Anonymous);
        return await Service(db, TestUser.Anonymous).TokenAsync(form, Urls);
    }

    private static Dictionary<string, string> CodeForm(string clientId, string code, string verifier) => new()
    {
        ["grant_type"] = "authorization_code",
        ["code"] = code,
        ["client_id"] = clientId,
        ["redirect_uri"] = Redirect,
        ["code_verifier"] = verifier,
        ["resource"] = Urls.Mcp
    };

    private static Dictionary<string, string> RefreshForm(string clientId, string refresh) => new()
    {
        ["grant_type"] = "refresh_token",
        ["refresh_token"] = refresh,
        ["client_id"] = clientId
    };

    private static async Task<ClaimsPrincipal?> ValidateAsync(TwoNucleos f, string token, DateTime? now = null)
    {
        await using var db = f.Context(TestUser.Anonymous);
        return await AiKeyAuthentication.ValidateAsync(db, token, now ?? DateTime.UtcNow);
    }

    [Theory]
    [InlineData("https://claude.ai/api/mcp/auth_callback", true)]
    [InlineData("https://chatgpt.com/connector_platform_oauth_redirect", true)]
    [InlineData("http://localhost:33418/callback", true)]
    [InlineData("http://127.0.0.1:5000/cb", true)]
    [InlineData("https://claude.ai.golpe.com/api/mcp/auth_callback", false)]
    [InlineData("https://golpe.com/callback", false)]
    [InlineData("http://claude.ai/api/mcp/auth_callback", false)]
    [InlineData("https://claude.ai/api/mcp/auth_callback#x", false)]
    public void OnlyKnownRedirectsAreAccepted(string redirect, bool allowed)
    {
        var service = new OAuthService(null!, TestUser.Anonymous, Options.Create(new McpOptions()));
        Assert.Equal(allowed, service.RedirectAllowed(redirect));
    }

    [Fact]
    public async Task RegistrationRefusesUnknownRedirects()
    {
        var f = await TwoNucleos.CreateAsync();
        var error = await Assert.ThrowsAsync<OAuthException>(() => RegisterAsync(f, "https://golpe.com/callback"));
        Assert.Equal("invalid_redirect_uri", error.Error);
    }

    [Fact]
    public async Task AuthorizeExchangeAndCallTheServerAsTheOwner()
    {
        var f = await TwoNucleos.CreateAsync();
        var clientId = await RegisterAsync(f);
        var (verifier, challenge) = Pkce();

        await using (var db = f.Context(f.A.Admin))
        {
            var info = await Service(db, f.A.Admin).CheckAsync(Request(clientId, challenge), Urls);
            Assert.Equal("Claude", info.ClientName);
            Assert.Equal("claude.ai", info.RedirectHost);
            Assert.Equal("Nucleo A", info.NucleoName);
            Assert.True(info.RequestsWrite);
        }

        var code = await AuthorizeAsync(f, f.A, clientId, challenge, AiKeyScope.Leitura);
        var tokens = await TokenAsync(f, CodeForm(clientId, code, verifier));
        Assert.Equal("Bearer", tokens.TokenType);
        Assert.Equal(3600, tokens.ExpiresIn);
        Assert.Equal("mcp:leitura", tokens.Scope);

        var principal = await ValidateAsync(f, tokens.AccessToken);
        Assert.NotNull(principal);
        Assert.Equal(f.A.AdminUserId.ToString(), principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(f.A.OrganizationId.ToString(), principal.FindFirstValue(CurrentUser.OrganizationClaim));
        Assert.Equal(nameof(AiKeyScope.Leitura), principal.FindFirstValue(AiKeyAuthentication.ScopeClaim));
        Assert.Equal("Claude", principal.FindFirstValue(AiKeyAuthentication.KeyNameClaim));
        // O token de renovacao nao serve para chamar o servidor.
        Assert.Null(await ValidateAsync(f, tokens.RefreshToken));

        // A conexao aparece na lista das chaves da pessoa, e a criacao entra no historico em nome dela.
        await using (var db = f.Context(f.A.Admin))
        {
            var keys = await new AiAccessKeyService(db, f.A.Admin, Options.Create(Settings)).ListMineAsync();
            var connection = Assert.Single(keys, k => k.Kind == AiKeyKind.OAuth);
            Assert.Equal("Claude", connection.Name);
            Assert.True(connection.IsActive);
            Assert.Contains(await db.AuditEntries.ToListAsync(),
                e => e.EntityType == "Chave de IA" && e.Action == AuditAction.Created && e.UserId == f.A.AdminUserId);
        }

        // O token vence (o aplicativo renova).
        Assert.Null(await ValidateAsync(f, tokens.AccessToken, DateTime.UtcNow.AddHours(2)));
    }

    [Fact]
    public async Task CodeIsSingleUseAndNeedsTheRightVerifier()
    {
        var f = await TwoNucleos.CreateAsync();
        var clientId = await RegisterAsync(f);
        var (verifier, challenge) = Pkce();
        var code = await AuthorizeAsync(f, f.A, clientId, challenge);

        var wrong = await Assert.ThrowsAsync<OAuthException>(() => TokenAsync(f, CodeForm(clientId, code, Pkce().Verifier)));
        Assert.Equal("invalid_grant", wrong.Error);
        var otherClient = await RegisterAsync(f);
        Assert.Equal("invalid_grant",
            (await Assert.ThrowsAsync<OAuthException>(() => TokenAsync(f, CodeForm(otherClient, code, verifier)))).Error);

        var tokens = await TokenAsync(f, CodeForm(clientId, code, verifier));
        Assert.NotNull(await ValidateAsync(f, tokens.AccessToken));

        // O mesmo codigo de novo: recusado, e a conexao feita com ele deixa de valer (o codigo pode ter vazado).
        var reuse = await Assert.ThrowsAsync<OAuthException>(() => TokenAsync(f, CodeForm(clientId, code, verifier)));
        Assert.Equal("invalid_grant", reuse.Error);
        Assert.Null(await ValidateAsync(f, tokens.AccessToken));
    }

    [Fact]
    public async Task RefreshRotatesTokensAndStopsWhenRevoked()
    {
        var f = await TwoNucleos.CreateAsync();
        var clientId = await RegisterAsync(f);
        var (verifier, challenge) = Pkce();
        var first = await TokenAsync(f, CodeForm(clientId, await AuthorizeAsync(f, f.A, clientId, challenge), verifier));

        var second = await TokenAsync(f, RefreshForm(clientId, first.RefreshToken));
        Assert.NotEqual(first.AccessToken, second.AccessToken);
        Assert.NotNull(await ValidateAsync(f, second.AccessToken));
        Assert.Null(await ValidateAsync(f, first.AccessToken));
        // O token de renovacao antigo nao vale mais.
        Assert.Equal("invalid_grant",
            (await Assert.ThrowsAsync<OAuthException>(() => TokenAsync(f, RefreshForm(clientId, first.RefreshToken)))).Error);

        // Revogada na tela: nem chama o servidor nem renova.
        await using (var db = f.Context(f.A.Admin))
        {
            var service = new AiAccessKeyService(db, f.A.Admin, Options.Create(Settings));
            await service.RevokeAsync((await service.ListMineAsync()).Single(k => k.Kind == AiKeyKind.OAuth).Id);
        }
        Assert.Null(await ValidateAsync(f, second.AccessToken));
        Assert.Equal("invalid_grant",
            (await Assert.ThrowsAsync<OAuthException>(() => TokenAsync(f, RefreshForm(clientId, second.RefreshToken)))).Error);
    }

    [Fact]
    public async Task ConnectingTheSameAppAgainReplacesTheOldConnection()
    {
        var f = await TwoNucleos.CreateAsync();
        var clientId = await RegisterAsync(f);
        var (v1, c1) = Pkce();
        var first = await TokenAsync(f, CodeForm(clientId, await AuthorizeAsync(f, f.A, clientId, c1), v1));
        var (v2, c2) = Pkce();
        var second = await TokenAsync(f, CodeForm(clientId, await AuthorizeAsync(f, f.A, clientId, c2), v2));

        Assert.Null(await ValidateAsync(f, first.AccessToken));
        Assert.NotNull(await ValidateAsync(f, second.AccessToken));
        await using var db = f.Context(f.A.Admin);
        Assert.Equal(1, await db.AiAccessKeys.CountAsync(k => k.Kind == AiKeyKind.OAuth && k.RevokedAt == null));
    }

    [Fact]
    public async Task DenyNationalOnlyAndWrongRequests()
    {
        var f = await TwoNucleos.CreateAsync();
        var clientId = await RegisterAsync(f);
        var (_, challenge) = Pkce();

        await using (var db = f.Context(f.A.Admin))
        {
            var service = Service(db, f.A.Admin);
            var denied = await service.DecideAsync(Request(clientId, challenge, approve: false), Urls);
            var query = QueryHelpers.ParseQuery(new Uri(denied.RedirectTo).Query);
            Assert.Equal("access_denied", query["error"].ToString());
            Assert.False(query.ContainsKey("code"));

            // Endereco de volta diferente do registrado, sem PKCE, ou para outro servidor: erro na tela, sem voltar.
            await Assert.ThrowsAsync<AppException>(() => service.CheckAsync(
                Request(clientId, challenge, redirect: "https://chatgpt.com/connector_platform_oauth_redirect"), Urls));
            var noPkce = Request(clientId, challenge);
            noPkce.CodeChallengeMethod = "plain";
            await Assert.ThrowsAsync<AppException>(() => service.CheckAsync(noPkce, Urls));
            var otherServer = Request(clientId, challenge);
            otherServer.Resource = "https://outro.servidor/mcp";
            await Assert.ThrowsAsync<AppException>(() => service.CheckAsync(otherServer, Urls));
            Assert.Equal(1, await db.OAuthAuthorizationCodes.CountAsync());
        }

        var national = new TestUser { Id = Guid.NewGuid(), Name = "Nacional", IsNational = true };
        await using (var db = f.Context(national))
            await Assert.ThrowsAsync<AppException>(() => Service(db, national).CheckAsync(Request(clientId, challenge), Urls));
    }

    [Fact]
    public async Task DeactivatedAccessCannotFinishOrRenew()
    {
        var f = await TwoNucleos.CreateAsync();
        var clientId = await RegisterAsync(f);
        var (verifier, challenge) = Pkce();
        var tokens = await TokenAsync(f, CodeForm(clientId, await AuthorizeAsync(f, f.A, clientId, challenge), verifier));

        await using (var db = f.SystemContext())
        {
            var admin = await db.Users.FirstAsync(u => u.Id == f.A.AdminUserId);
            admin.IsActive = false;
            await db.SaveChangesAsync();
        }

        Assert.Null(await ValidateAsync(f, tokens.AccessToken));
        Assert.Equal("invalid_grant",
            (await Assert.ThrowsAsync<OAuthException>(() => TokenAsync(f, RefreshForm(clientId, tokens.RefreshToken)))).Error);
    }
}
