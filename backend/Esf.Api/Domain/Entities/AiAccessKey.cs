namespace Esf.Api.Domain.Entities;

/// <summary>
/// Chave de acesso para IA (Claude, ChatGPT...): a IA chama o servidor MCP (/mcp) com ela e age como a pessoa dona da
/// chave, no nucleo dela e com o perfil que ela tiver na hora (lido do banco a cada pedido). Revogavel a qualquer
/// momento e com validade; so o hash do codigo fica no banco.
/// </summary>
public class AiAccessKey : IOrganizationOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid OrganizationId { get; set; }

    public Guid UserId { get; set; }
    public User? User { get; set; }

    /// <summary>Nome dado por quem criou (ex.: "Claude do notebook"); aparece no historico como "via IA".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Comeco do codigo, para reconhecer a chave na lista (o codigo inteiro so aparece na criacao).</summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>SHA-256 do codigo.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public AiKeyScope Scope { get; set; } = AiKeyScope.Leitura;

    /// <summary>Chave colada na IA ou conexao por login (OAuth).</summary>
    public AiKeyKind Kind { get; set; } = AiKeyKind.Chave;

    /// <summary>
    /// Conexao OAuth: o cliente registrado (OAuthClient.ClientId). TokenHash e o do token de acesso, que vence em
    /// AccessTokenExpiresAt e e trocado junto com o de renovacao (RefreshTokenHash); ExpiresAt anda a cada renovacao.
    /// </summary>
    public string? ClientId { get; set; }
    public DateTime? AccessTokenExpiresAt { get; set; }
    public string? RefreshTokenHash { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }

    /// <summary>Ultimo pedido feito com a chave (atualizado no maximo uma vez por minuto).</summary>
    public DateTime? LastUsedAt { get; set; }

    public DateTime? RevokedAt { get; set; }
    public Guid? RevokedByUserId { get; set; }
}
