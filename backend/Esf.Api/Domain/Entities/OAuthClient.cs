namespace Esf.Api.Domain.Entities;

/// <summary>
/// Aplicativo de IA que se registrou sozinho para conectar pelo login da plataforma (OAuth, registro dinamico do RFC
/// 7591): o claude.ai, o ChatGPT, o Claude Code... Nao e de nucleo nenhum (o registro e anonimo, antes de qualquer
/// login) e nao da acesso a nada sozinho: so serve para a pessoa autorizar na tela Autorizar.
/// </summary>
public class OAuthClient
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Identificador entregue ao aplicativo (publico; nao ha segredo: cliente publico com PKCE).</summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>Nome que o aplicativo informou (mostrado na tela Autorizar e no nome da conexao).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Enderecos de volta permitidos, um por linha (sempre dentro de Mcp:OAuthRedirectPrefixes ou locais).</summary>
    public string RedirectUris { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
