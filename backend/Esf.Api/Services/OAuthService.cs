using System.Security.Cryptography;
using System.Text;
using Esf.Api.Common;
using Esf.Api.Data;
using Esf.Api.Domain;
using Esf.Api.Domain.Entities;
using Esf.Api.Dtos;
using Esf.Api.Mcp;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Esf.Api.Services;

/// <summary>
/// Login da plataforma para aplicativos de IA (OAuth 2.1 como pede a especificacao do MCP): registro dinamico do
/// cliente, tela Autorizar (a pessoa logada escolhe se a IA so consulta ou tambem grava), codigo de uso unico com PKCE
/// e tokens de acesso curtos com renovacao. Cada conexao e uma AiAccessKey (Kind = OAuth): aparece e e revogada na
/// mesma tela das chaves, e o servidor MCP confere do mesmo jeito.
/// </summary>
public class OAuthService
{
    private const int CodeMinutes = 2;
    private const int MaxRedirectUris = 10;

    private readonly EsfDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly McpOptions _options;

    public OAuthService(EsfDbContext db, ICurrentUser currentUser, IOptions<McpOptions> options)
    {
        _db = db;
        _currentUser = currentUser;
        _options = options.Value;
    }

    // ---------- registro dinamico (RFC 7591), anonimo ----------

    public async Task<OAuthRegistrationResponse> RegisterClientAsync(OAuthRegistrationRequest request)
    {
        var uris = (request.RedirectUris ?? new List<string>()).Select(u => u.Trim()).Where(u => u.Length > 0).Distinct().ToList();
        if (uris.Count == 0)
            throw new OAuthException("invalid_redirect_uri", "Informe ao menos um redirect_uri.");
        if (uris.Count > MaxRedirectUris || uris.Any(u => u.Length > 1000))
            throw new OAuthException("invalid_redirect_uri", "redirect_uris demais ou longos demais.");
        var refused = uris.FirstOrDefault(u => !RedirectAllowed(u));
        if (refused is not null)
            throw new OAuthException("invalid_redirect_uri",
                $"Este servidor nao aceita voltar para {refused}. Peca a quem administra a plataforma para incluir o endereco em Mcp:OAuthRedirectPrefixes.");
        if (request.GrantTypes is { Count: > 0 } grants && !grants.Contains("authorization_code"))
            throw new OAuthException("invalid_client_metadata", "Este servidor so aceita o fluxo authorization_code.");

        var name = string.IsNullOrWhiteSpace(request.ClientName) ? "Aplicativo de IA" : request.ClientName.Trim();
        if (name.Length > 120) name = name[..120];

        var client = new OAuthClient
        {
            ClientId = "esfc_" + WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(18)),
            Name = name,
            RedirectUris = string.Join('\n', uris),
            CreatedAt = DateTime.UtcNow
        };
        _db.OAuthClients.Add(client);
        await _db.SaveChangesAsync();

        // Cliente publico (sem segredo): a protecao e o PKCE, como pede o OAuth 2.1.
        return new OAuthRegistrationResponse(client.ClientId, new DateTimeOffset(client.CreatedAt).ToUnixTimeSeconds(),
            client.Name, uris, new[] { "authorization_code", "refresh_token" }, new[] { "code" }, "none",
            string.Join(' ', OAuthScopes.Supported));
    }

    // ---------- tela Autorizar (pessoa logada) ----------

    /// <summary>Confere o pedido e diz o que mostrar. Erro aqui aparece na tela e nunca volta para o aplicativo.</summary>
    public async Task<OAuthAuthorizationInfoDto> CheckAsync(OAuthAuthorizationRequest request, McpUrls urls)
    {
        var (client, redirect) = await ValidateAsync(request, urls);
        var me = _currentUser.RequireId();
        var user = await _db.Users.Where(u => u.Id == me)
                       .Select(u => new { Name = u.Volunteer != null ? u.Volunteer.Name : u.Name })
                       .FirstOrDefaultAsync()
                   ?? throw new AppException("Conectar uma IA vale só para quem é de um núcleo.");
        var nucleo = await _db.Organizations.Select(o => o.Name).FirstOrDefaultAsync() ?? "";
        return new OAuthAuthorizationInfoDto(client.Name, HostOf(redirect), user.Name, nucleo,
            OAuthScopes.RequestsWrite(request.Scope));
    }

    /// <summary>Autorizou: cria o codigo e devolve o endereco de volta com ele. Recusou: o endereco de volta com o erro.</summary>
    public async Task<OAuthRedirectDto> DecideAsync(OAuthDecisionRequest request, McpUrls urls)
    {
        var (client, redirect) = await ValidateAsync(request, urls);
        var me = _currentUser.RequireId();

        var query = new Dictionary<string, string?>();
        if (request.Approve)
        {
            var code = "esfa_" + WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var now = DateTime.UtcNow;
            _db.OAuthAuthorizationCodes.Add(new OAuthAuthorizationCode
            {
                UserId = me,
                CodeHash = AiKeyAuthentication.Hash(code),
                ClientId = client.ClientId,
                RedirectUri = redirect,
                CodeChallenge = request.CodeChallenge!,
                Scope = request.GrantedScope ?? AiKeyScope.Leitura,
                Resource = urls.Mcp,
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(CodeMinutes)
            });
            await _db.SaveChangesAsync();
            query["code"] = code;
        }
        else
        {
            query["error"] = "access_denied";
            query["error_description"] = "A pessoa recusou a conexao.";
        }

        if (!string.IsNullOrEmpty(request.State)) query["state"] = request.State;
        // RFC 9207: quem emitiu a resposta (o aplicativo confere e se protege de confusao entre servidores).
        query["iss"] = urls.Issuer;
        return new OAuthRedirectDto(QueryHelpers.AddQueryString(redirect, query));
    }

    // ---------- token (anonimo; o aplicativo prova com o codigo e o code_verifier, ou com o token de renovacao) ----------

    public Task<OAuthTokenResponse> TokenAsync(IReadOnlyDictionary<string, string> form, McpUrls urls) =>
        form.GetValueOrDefault("grant_type") switch
        {
            "authorization_code" => ExchangeCodeAsync(form, urls),
            "refresh_token" => RefreshAsync(form, urls),
            _ => throw new OAuthException("unsupported_grant_type", "Use authorization_code ou refresh_token.")
        };

    private async Task<OAuthTokenResponse> ExchangeCodeAsync(IReadOnlyDictionary<string, string> form, McpUrls urls)
    {
        var codeValue = form.GetValueOrDefault("code") ?? throw new OAuthException("invalid_request", "Falta o code.");
        var clientId = form.GetValueOrDefault("client_id") ?? throw new OAuthException("invalid_request", "Falta o client_id.");
        var verifier = form.GetValueOrDefault("code_verifier") ?? throw new OAuthException("invalid_request", "Falta o code_verifier.");
        var now = DateTime.UtcNow;

        // Ainda sem nucleo: e o codigo que diz qual e (mesma excecao do login e da chave de IA).
        var codeHash = AiKeyAuthentication.Hash(codeValue);
        var code = await _db.OAuthAuthorizationCodes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.CodeHash == codeHash);
        if (code is null) throw InvalidGrant("Codigo desconhecido.");
        if (code.UsedAt is not null)
        {
            // Codigo usado duas vezes: pode ter vazado. A conexao feita com ele deixa de valer.
            if (code.AccessKeyId is { } leaked)
            {
                var key = await _db.AiAccessKeys.IgnoreQueryFilters().FirstOrDefaultAsync(k => k.Id == leaked);
                if (key is not null && key.RevokedAt is null) key.RevokedAt = now;
                await _db.SaveChangesAsync();
            }
            throw InvalidGrant("Codigo ja usado.");
        }
        if (code.ExpiresAt <= now) throw InvalidGrant("Codigo vencido.");
        if (code.ClientId != clientId) throw InvalidGrant("O codigo e de outro cliente.");
        if (form.TryGetValue("redirect_uri", out var redirect) && redirect != code.RedirectUri)
            throw InvalidGrant("redirect_uri diferente do pedido de autorizacao.");
        if (!PkceMatches(verifier, code.CodeChallenge)) throw InvalidGrant("code_verifier nao confere.");
        CheckResource(form, code.Resource);

        var user = await _db.Users.IgnoreQueryFilters()
            .Where(u => u.Id == code.UserId && u.IsActive && u.OrganizationId == code.OrganizationId)
            .Select(u => new { u.Id })
            .FirstOrDefaultAsync();
        if (user is null) throw InvalidGrant("O acesso de quem autorizou nao esta mais ativo.");
        var clientName = await _db.OAuthClients.Where(c => c.ClientId == clientId).Select(c => c.Name).FirstOrDefaultAsync()
                         ?? "Aplicativo de IA";

        code.UsedAt = now;

        // Daqui em diante, o nucleo e o de quem autorizou: o filtro vale e o historico registra a conexao.
        _db.OrganizationOverride = code.OrganizationId;

        // Conectar de novo o mesmo aplicativo troca a conexao anterior.
        var previous = await _db.AiAccessKeys
            .Where(k => k.UserId == user.Id && k.Kind == AiKeyKind.OAuth && k.ClientId == clientId && k.RevokedAt == null)
            .ToListAsync();
        foreach (var old in previous) old.RevokedAt = now;

        var access = AiKeyAuthentication.NewToken();
        var refresh = NewRefreshToken();
        var connection = new AiAccessKey
        {
            OrganizationId = code.OrganizationId,
            UserId = user.Id,
            Kind = AiKeyKind.OAuth,
            ClientId = clientId,
            Name = clientName.Length > 80 ? clientName[..80] : clientName,
            Prefix = "oauth",
            Scope = code.Scope,
            TokenHash = AiKeyAuthentication.Hash(access),
            AccessTokenExpiresAt = now.AddMinutes(AccessTokenMinutes),
            RefreshTokenHash = AiKeyAuthentication.Hash(refresh),
            CreatedAt = now,
            ExpiresAt = now.AddDays(Math.Max(1, _options.KeyLifetimeDays))
        };
        _db.AiAccessKeys.Add(connection);
        code.AccessKeyId = connection.Id;

        // O pedido de token nao tem pessoa logada (o AuditInterceptor nao grava): o historico vai em nome de quem autorizou.
        await AuditTrail.RecordAsync(_db, user.Id, CancellationToken.None);
        await _db.SaveChangesAsync();

        return new OAuthTokenResponse(access, "Bearer", AccessTokenMinutes * 60, refresh, OAuthScopes.For(connection.Scope));
    }

    private async Task<OAuthTokenResponse> RefreshAsync(IReadOnlyDictionary<string, string> form, McpUrls urls)
    {
        var refreshValue = form.GetValueOrDefault("refresh_token")
                           ?? throw new OAuthException("invalid_request", "Falta o refresh_token.");
        var now = DateTime.UtcNow;

        var refreshHash = AiKeyAuthentication.Hash(refreshValue);
        var connection = await _db.AiAccessKeys.IgnoreQueryFilters()
            .Include(k => k.User)
            .FirstOrDefaultAsync(k => k.Kind == AiKeyKind.OAuth && k.RefreshTokenHash == refreshHash);
        if (connection is null) throw InvalidGrant("Token de renovacao desconhecido.");
        if (connection.RevokedAt is not null) throw InvalidGrant("A conexao foi revogada.");
        if (connection.ExpiresAt <= now) throw InvalidGrant("A conexao venceu; conecte de novo.");
        if (form.TryGetValue("client_id", out var clientId) && clientId != connection.ClientId)
            throw InvalidGrant("O token e de outro cliente.");
        if (connection.User is not { IsActive: true } || connection.User.OrganizationId != connection.OrganizationId)
            throw InvalidGrant("O acesso de quem autorizou nao esta mais ativo.");
        CheckResource(form, urls.Mcp);

        // Troca os dois tokens (o de renovacao antigo deixa de valer) e estende a validade da conexao.
        var access = AiKeyAuthentication.NewToken();
        var refresh = NewRefreshToken();
        connection.TokenHash = AiKeyAuthentication.Hash(access);
        connection.AccessTokenExpiresAt = now.AddMinutes(AccessTokenMinutes);
        connection.RefreshTokenHash = AiKeyAuthentication.Hash(refresh);
        connection.ExpiresAt = now.AddDays(Math.Max(1, _options.KeyLifetimeDays));
        await _db.SaveChangesAsync();

        return new OAuthTokenResponse(access, "Bearer", AccessTokenMinutes * 60, refresh, OAuthScopes.For(connection.Scope));
    }

    // ---------- regras ----------

    private int AccessTokenMinutes => Math.Clamp(_options.AccessTokenMinutes, 5, 24 * 60);

    /// <summary>Endereco de volta aceito: local (aplicativo instalado) ou dentro de Mcp:OAuthRedirectPrefixes.</summary>
    public bool RedirectAllowed(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || !string.IsNullOrEmpty(parsed.Fragment)) return false;
        if (parsed.Scheme == Uri.UriSchemeHttp && parsed.IsLoopback) return true;

        foreach (var prefix in _options.OAuthRedirectPrefixes.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            if (!uri.StartsWith(prefix, StringComparison.Ordinal)) continue;
            // Prefixo web: o host tem que ser exatamente o mesmo (https://claude.ai nao pode virar claude.ai.outro.com).
            if (Uri.TryCreate(prefix, UriKind.Absolute, out var p) && (p.Scheme == Uri.UriSchemeHttps || p.Scheme == Uri.UriSchemeHttp))
            {
                if (parsed.Scheme == p.Scheme && string.Equals(parsed.Host, p.Host, StringComparison.OrdinalIgnoreCase)) return true;
                continue;
            }
            return true;
        }
        return false;
    }

    private async Task<(OAuthClient Client, string Redirect)> ValidateAsync(OAuthAuthorizationRequest request, McpUrls urls)
    {
        if (_currentUser.OrganizationId is null)
            throw new AppException("Conectar uma IA vale só para quem é de um núcleo.");

        var client = string.IsNullOrWhiteSpace(request.ClientId)
            ? null
            : await _db.OAuthClients.FirstOrDefaultAsync(c => c.ClientId == request.ClientId);
        if (client is null)
            throw new AppException("O aplicativo que pediu a conexão não está registrado. Tente conectar de novo pelo aplicativo.");

        var registered = client.RedirectUris.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var redirect = request.RedirectUri;
        if (string.IsNullOrWhiteSpace(redirect) && registered.Length == 1) redirect = registered[0];
        if (string.IsNullOrWhiteSpace(redirect) || !registered.Any(r => SameRedirect(r, redirect)) || !RedirectAllowed(redirect))
            throw new AppException("O endereço de volta do aplicativo não confere com o registro. Tente conectar de novo pelo aplicativo.");

        if (request.ResponseType != "code")
            throw new AppException("O aplicativo pediu um tipo de autorização que a plataforma não aceita.");
        if (string.IsNullOrWhiteSpace(request.CodeChallenge) || request.CodeChallengeMethod != "S256"
            || request.CodeChallenge.Length is < 43 or > 128)
            throw new AppException("O aplicativo não mandou a proteção PKCE (S256) que a plataforma exige.");
        if (!string.IsNullOrWhiteSpace(request.Resource) && McpUrls.Normalize(request.Resource) != McpUrls.Normalize(urls.Mcp))
            throw new AppException("O aplicativo pediu acesso a outro servidor, não a esta plataforma.");

        return (client, redirect);
    }

    /// <summary>Iguais, ou os dois locais no mesmo caminho com outra porta (RFC 8252: o aplicativo escolhe a porta na hora).</summary>
    private static bool SameRedirect(string registered, string requested)
    {
        if (registered == requested) return true;
        if (!Uri.TryCreate(registered, UriKind.Absolute, out var a) || !Uri.TryCreate(requested, UriKind.Absolute, out var b)) return false;
        return a.IsLoopback && b.IsLoopback && a.Scheme == b.Scheme && a.Host == b.Host
               && a.AbsolutePath == b.AbsolutePath && a.Query == b.Query;
    }

    private static bool PkceMatches(string verifier, string challenge)
    {
        if (verifier.Length is < 43 or > 128) return false;
        var computed = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(challenge));
    }

    private static void CheckResource(IReadOnlyDictionary<string, string> form, string expected)
    {
        if (form.TryGetValue("resource", out var resource) && !string.IsNullOrWhiteSpace(resource)
            && McpUrls.Normalize(resource) != McpUrls.Normalize(expected))
            throw new OAuthException("invalid_target", "O token so vale para o servidor MCP desta plataforma.");
    }

    private static string HostOf(string redirect) =>
        Uri.TryCreate(redirect, UriKind.Absolute, out var uri)
            ? uri.IsLoopback ? "um aplicativo neste computador" : uri.Host.Length > 0 ? uri.Host : uri.Scheme
            : redirect;

    private static string NewRefreshToken() => "esfr_" + WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    private static OAuthException InvalidGrant(string description) => new("invalid_grant", description);
}
