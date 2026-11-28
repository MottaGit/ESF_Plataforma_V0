namespace Esf.Api.Domain.Entities;

/// <summary>
/// Codigo entregue ao aplicativo de IA quando a pessoa clica em Autorizar: vale poucos minutos e uma vez so, e so
/// vira token com o code_verifier do PKCE. So o hash fica no banco.
/// </summary>
public class OAuthAuthorizationCode : IOrganizationOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid OrganizationId { get; set; }

    public Guid UserId { get; set; }
    public User? User { get; set; }

    public string CodeHash { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = string.Empty;

    /// <summary>BASE64URL(SHA-256(code_verifier)), enviado pelo aplicativo no pedido de autorizacao.</summary>
    public string CodeChallenge { get; set; } = string.Empty;

    /// <summary>O que a pessoa escolheu deixar a IA fazer.</summary>
    public AiKeyScope Scope { get; set; }

    /// <summary>Endereco do servidor MCP para o qual o token vale (RFC 8707).</summary>
    public string Resource { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }

    /// <summary>Conexao criada com este codigo (usar o codigo de novo revoga a conexao).</summary>
    public Guid? AccessKeyId { get; set; }
}
