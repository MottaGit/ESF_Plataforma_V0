using System.Text.Json;
using Esf.Api.Common;
using Esf.Api.Services;
using Microsoft.Extensions.Options;

namespace Esf.Api.Mcp;

/// <summary>
/// Rotas publicas do login OAuth dos aplicativos de IA, como a especificacao de autorizacao do MCP pede: metadados
/// do recurso (RFC 9728) e do servidor de autorizacao (RFC 8414), registro dinamico (RFC 7591) e token. A tela
/// Autorizar fica no site (/autorizar) e fala com a API por /api/oauth/authorization (OAuthController).
/// </summary>
public static class OAuthEndpoints
{
    public static void MapEsfOAuth(this WebApplication app)
    {
        // Metadados do recurso: no endereco com o caminho do /mcp e no da raiz (os clientes tentam os dois).
        foreach (var path in new[] { "/.well-known/oauth-protected-resource" + McpSetup.Path, "/.well-known/oauth-protected-resource" })
        {
            app.MapGet(path, (HttpRequest request, IOptions<McpOptions> options, IConfiguration configuration) =>
                {
                    var urls = McpUrls.From(options.Value, request, configuration);
                    return Results.Json(new Dictionary<string, object>
                    {
                        ["resource"] = urls.Mcp,
                        ["authorization_servers"] = new[] { urls.Issuer },
                        ["scopes_supported"] = OAuthScopes.Supported,
                        ["bearer_methods_supported"] = new[] { "header" },
                        ["resource_name"] = "Ctrl ESF"
                    });
                })
                .AllowAnonymous()
                .RequireCors(McpOptions.PublicCorsPolicy)
                .ExcludeFromDescription();
        }

        app.MapGet("/.well-known/oauth-authorization-server", (HttpRequest request, IOptions<McpOptions> options, IConfiguration configuration) =>
            {
                var urls = McpUrls.From(options.Value, request, configuration);
                return Results.Json(new Dictionary<string, object>
                {
                    ["issuer"] = urls.Issuer,
                    ["authorization_endpoint"] = urls.AuthorizationEndpoint,
                    ["token_endpoint"] = urls.TokenEndpoint,
                    ["registration_endpoint"] = urls.RegistrationEndpoint,
                    ["response_types_supported"] = new[] { "code" },
                    ["response_modes_supported"] = new[] { "query" },
                    ["grant_types_supported"] = new[] { "authorization_code", "refresh_token" },
                    ["code_challenge_methods_supported"] = new[] { "S256" },
                    ["token_endpoint_auth_methods_supported"] = new[] { "none" },
                    ["scopes_supported"] = OAuthScopes.Supported,
                    ["authorization_response_iss_parameter_supported"] = true,
                    ["client_id_metadata_document_supported"] = false
                });
            })
            .AllowAnonymous()
            .RequireCors(McpOptions.PublicCorsPolicy)
            .ExcludeFromDescription();

        app.MapPost("/oauth/register", async (HttpRequest request, OAuthService oauth) =>
            {
                OAuthRegistrationRequest? body = null;
                if (request.HasJsonContentType())
                {
                    try
                    {
                        body = await request.ReadFromJsonAsync<OAuthRegistrationRequest>();
                    }
                    catch (JsonException)
                    {
                        body = null;
                    }
                }
                if (body is null) return Error(new OAuthException("invalid_client_metadata", "Corpo JSON invalido."));

                try
                {
                    return Results.Json(await oauth.RegisterClientAsync(body), statusCode: StatusCodes.Status201Created);
                }
                catch (OAuthException error)
                {
                    return Error(error);
                }
            })
            .AllowAnonymous()
            .RequireCors(McpOptions.PublicCorsPolicy)
            .RequireRateLimiting(McpOptions.OAuthRateLimitPolicy)
            .ExcludeFromDescription();

        app.MapPost("/oauth/token", async (HttpContext http, OAuthService oauth, IOptions<McpOptions> options, IConfiguration configuration) =>
            {
                // Resposta com token nunca vai para cache (RFC 6749 §5.1).
                http.Response.Headers.CacheControl = "no-store";
                http.Response.Headers.Pragma = "no-cache";
                if (!http.Request.HasFormContentType)
                    return Error(new OAuthException("invalid_request", "Use application/x-www-form-urlencoded."));

                var form = await http.Request.ReadFormAsync();
                var values = form.ToDictionary(pair => pair.Key, pair => pair.Value.ToString());
                try
                {
                    return Results.Json(await oauth.TokenAsync(values, McpUrls.From(options.Value, http.Request, configuration)));
                }
                catch (OAuthException error)
                {
                    return Error(error);
                }
            })
            .AllowAnonymous()
            .RequireCors(McpOptions.PublicCorsPolicy)
            .RequireRateLimiting(McpOptions.OAuthRateLimitPolicy)
            .DisableAntiforgery()
            .ExcludeFromDescription();
    }

    private static IResult Error(OAuthException error) => Results.Json(
        new Dictionary<string, string> { ["error"] = error.Error, ["error_description"] = error.Message },
        statusCode: error.StatusCode);
}
