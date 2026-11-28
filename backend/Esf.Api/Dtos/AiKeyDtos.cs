using System.ComponentModel.DataAnnotations;
using Esf.Api.Domain;

namespace Esf.Api.Dtos;

/// <summary>Chave de acesso para IA, sem o codigo (que so aparece uma vez, na criacao).</summary>
public record AiKeyDto(
    Guid Id,
    string Name,
    // Comeco do codigo, para reconhecer a chave.
    string Prefix,
    AiKeyScope Scope,
    // Chave colada na IA ou conexao pelo login (OAuth: o nome e o do aplicativo).
    AiKeyKind Kind,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    DateTime? LastUsedAt,
    DateTime? RevokedAt,
    // Ainda vale (nao foi revogada nem venceu).
    bool IsActive,
    Guid UserId,
    // Dona da chave (na lista do nucleo, para o administrador).
    string UserName);

/// <summary>Configuracoes › Conectar uma IA: endereco do servidor MCP e as chaves.</summary>
public record AiKeysDto(
    // Endereco que a pessoa cola na IA (ex.: https://api.../mcp).
    string McpUrl,
    // Validade de uma chave nova, em dias.
    int KeyLifetimeDays,
    IReadOnlyList<AiKeyDto> Keys);

/// <summary>Chave criada: o codigo vem so nesta resposta.</summary>
public record CreatedAiKeyDto(AiKeyDto Key, string Token);

public class CreateAiKeyRequest
{
    [Required(ErrorMessage = "Dê um nome para a chave (por exemplo, \"Claude do notebook\").")]
    [StringLength(80, MinimumLength = 2, ErrorMessage = "O nome deve ter entre 2 e 80 caracteres.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Escolha o que a IA pode fazer.")]
    public AiKeyScope? Scope { get; set; }
}
