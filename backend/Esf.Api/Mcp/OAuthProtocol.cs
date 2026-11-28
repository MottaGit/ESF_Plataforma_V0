using System.Text.Json.Serialization;

namespace Esf.Api.Mcp;

// Formatos do protocolo OAuth (nomes em snake_case, como pedem os RFCs). Ficam fora do contrato OpenAPI da tela.

/// <summary>Erro do OAuth: { error, error_description } (RFC 6749 §5.2, RFC 7591 §3.2.2).</summary>
public sealed class OAuthException : Exception
{
    public OAuthException(string error, string description, int statusCode = StatusCodes.Status400BadRequest)
        : base(description)
    {
        Error = error;
        StatusCode = statusCode;
    }

    public string Error { get; }
    public int StatusCode { get; }
}

/// <summary>Pedido de registro dinamico de cliente (RFC 7591).</summary>
public sealed class OAuthRegistrationRequest
{
    [JsonPropertyName("redirect_uris")] public List<string>? RedirectUris { get; set; }
    [JsonPropertyName("client_name")] public string? ClientName { get; set; }
    [JsonPropertyName("token_endpoint_auth_method")] public string? TokenEndpointAuthMethod { get; set; }
    [JsonPropertyName("grant_types")] public List<string>? GrantTypes { get; set; }
    [JsonPropertyName("response_types")] public List<string>? ResponseTypes { get; set; }
    [JsonPropertyName("scope")] public string? Scope { get; set; }
}

public sealed record OAuthRegistrationResponse(
    [property: JsonPropertyName("client_id")] string ClientId,
    [property: JsonPropertyName("client_id_issued_at")] long ClientIdIssuedAt,
    [property: JsonPropertyName("client_name")] string ClientName,
    [property: JsonPropertyName("redirect_uris")] IReadOnlyList<string> RedirectUris,
    [property: JsonPropertyName("grant_types")] IReadOnlyList<string> GrantTypes,
    [property: JsonPropertyName("response_types")] IReadOnlyList<string> ResponseTypes,
    [property: JsonPropertyName("token_endpoint_auth_method")] string TokenEndpointAuthMethod,
    [property: JsonPropertyName("scope")] string Scope);

public sealed record OAuthTokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("token_type")] string TokenType,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("scope")] string Scope);

/// <summary>Escopos que a IA pode pedir (a pessoa escolhe na tela Autorizar).</summary>
public static class OAuthScopes
{
    public const string Read = "mcp:leitura";
    public const string Write = "mcp:escrita";
    public static readonly string[] Supported = { Read, Write };

    public static string For(Domain.AiKeyScope scope) =>
        scope == Domain.AiKeyScope.LeituraEscrita ? $"{Read} {Write}" : Read;

    public static bool RequestsWrite(string? scope) =>
        (scope ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(Write);
}
