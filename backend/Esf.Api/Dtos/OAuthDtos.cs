using System.ComponentModel.DataAnnotations;
using Esf.Api.Domain;

namespace Esf.Api.Dtos;

/// <summary>
/// Pedido de autorizacao de um aplicativo de IA (OAuth), como chegou na tela /autorizar: os parametros do endereco,
/// repassados pela tela.
/// </summary>
public class OAuthAuthorizationRequest
{
    public string? ResponseType { get; set; }
    public string? ClientId { get; set; }
    public string? RedirectUri { get; set; }
    public string? State { get; set; }
    public string? CodeChallenge { get; set; }
    public string? CodeChallengeMethod { get; set; }
    public string? Scope { get; set; }
    public string? Resource { get; set; }
}

/// <summary>O que a tela Autorizar mostra.</summary>
public record OAuthAuthorizationInfoDto(
    // Nome que o aplicativo informou ao se registrar (ex.: "Claude").
    string ClientName,
    // Para onde a pessoa volta depois de autorizar (ex.: claude.ai).
    string RedirectHost,
    string UserName,
    string NucleoName,
    // O aplicativo pediu para gravar (a pessoa escolhe de qualquer jeito).
    bool RequestsWrite);

/// <summary>Autorizar (com o que a IA pode fazer) ou recusar.</summary>
public class OAuthDecisionRequest : OAuthAuthorizationRequest
{
    public bool Approve { get; set; }

    [Required(ErrorMessage = "Escolha o que a IA pode fazer.")]
    public AiKeyScope? GrantedScope { get; set; }
}

/// <summary>Endereco para onde a tela leva a pessoa de volta ao aplicativo (com o codigo, ou com a recusa).</summary>
public record OAuthRedirectDto(string RedirectTo);
