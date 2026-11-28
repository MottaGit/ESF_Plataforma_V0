using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Esf.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Esf.Api.Common;

/// <summary>
/// Login da IA no servidor MCP (/mcp) por chave de acesso (AiAccessKey). Vale so la: o JWT da tela nao entra no /mcp e
/// a chave nao entra no /api. A cada pedido, perfil, nucleo e situacao do acesso sao lidos do banco, entao revogar a
/// chave, desativar o acesso ou mudar o perfil valem na hora (ao contrario do JWT, que vale 12 h).
/// </summary>
public static class AiKeyAuthentication
{
    public const string Scheme = "ChaveIa";

    /// <summary>Id da chave usada no pedido.</summary>
    public const string KeyIdClaim = "chave_ia";

    /// <summary>Nome da chave (vai para o historico de alteracoes: "via IA").</summary>
    public const string KeyNameClaim = "chave_ia_nome";

    /// <summary>O que a chave deixa fazer (AiKeyScope).</summary>
    public const string ScopeClaim = "chave_ia_escopo";

    public const string TokenPrefix = "esf_";

    /// <summary>Codigo novo: "esf_" + 32 bytes aleatorios.</summary>
    public static string NewToken() => TokenPrefix + WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Politica do /mcp: so a chave de IA (o esquema padrao, JWT da tela, nao vale aqui).</summary>
    public static void AddMcpPolicy(Microsoft.AspNetCore.Authorization.AuthorizationOptions options) =>
        options.AddPolicy(Policies.Mcp, policy => policy
            .AddAuthenticationSchemes(Scheme)
            .RequireAuthenticatedUser()
            .RequireClaim(KeyIdClaim));

    /// <summary>Comeco do codigo mostrado na lista.</summary>
    public static string PrefixOf(string token) => token[..Math.Min(12, token.Length)];

    /// <summary>
    /// Confere a chave e monta quem esta pedindo, com as mesmas claims do JWT (assim CurrentUser, filtro por nucleo e
    /// historico funcionam igual). Null: chave desconhecida, revogada, vencida, ou acesso desativado ou sem nucleo.
    /// </summary>
    public static async Task<ClaimsPrincipal?> ValidateAsync(EsfDbContext db, string token, DateTime now)
    {
        if (!token.StartsWith(TokenPrefix, StringComparison.Ordinal)) return null;

        var hash = Hash(token);
        // Ainda nao ha nucleo (e a chave que diz qual e): mesma excecao do login e do link de acesso.
        var key = await db.AiAccessKeys.IgnoreQueryFilters()
            .Include(k => k.User)
            .FirstOrDefaultAsync(k => k.TokenHash == hash);
        var user = key?.User;
        if (key is null || user is null) return null;
        if (key.RevokedAt is not null || key.ExpiresAt <= now) return null;
        // Conexao OAuth: o token de acesso vence antes (o aplicativo renova com o de renovacao).
        if (key.AccessTokenExpiresAt is { } accessExpires && accessExpires <= now) return null;
        if (!user.IsActive || user.OrganizationId != key.OrganizationId) return null;

        if (key.LastUsedAt is null || key.LastUsedAt < now.AddMinutes(-1))
        {
            key.LastUsedAt = now;
            await db.SaveChangesAsync();
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(CurrentUser.OrganizationClaim, key.OrganizationId.ToString()),
            new(KeyIdClaim, key.Id.ToString()),
            new(KeyNameClaim, key.Name),
            new(ScopeClaim, key.Scope.ToString())
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme));
    }
}

public class AiKeyAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly IServiceScopeFactory _scopes;

    public AiKeyAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
        UrlEncoder encoder, IServiceScopeFactory scopes) : base(options, logger, encoder)
    {
        _scopes = scopes;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        const string bearer = "Bearer ";
        if (!header.StartsWith(bearer, StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();

        var token = header[bearer.Length..].Trim();
        if (!token.StartsWith(AiKeyAuthentication.TokenPrefix, StringComparison.Ordinal))
            return AuthenticateResult.NoResult();

        // Contexto proprio: o do pedido guardaria quem esta logado antes do login (CurrentUser le as claims ao ser
        // criado) e as ferramentas veriam o pedido como anonimo.
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EsfDbContext>();
        var principal = await AiKeyAuthentication.ValidateAsync(db, token, DateTime.UtcNow);

        return principal is null
            ? AuthenticateResult.Fail("Chave de acesso invalida, revogada ou vencida.")
            : AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    // Clientes MCP esperam o desafio "Bearer" com o endereco dos metadados do recurso (RFC 9728): e por ele que o
    // aplicativo de IA descobre o login OAuth. A mensagem segue o formato { message } da API.
    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var urls = Mcp.McpUrls.From(Context.RequestServices.GetRequiredService<IOptions<McpOptions>>().Value, Request,
            Context.RequestServices.GetRequiredService<IConfiguration>());
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = $"Bearer realm=\"esf\", resource_metadata=\"{urls.ResourceMetadata}\"";
        await Response.WriteAsJsonAsync(new
        {
            message = "Chave de acesso inválida, revogada ou vencida. Crie outra em Configurações › Conectar uma IA."
        });
    }
}
