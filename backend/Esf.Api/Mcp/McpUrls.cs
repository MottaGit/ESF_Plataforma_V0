using Esf.Api.Common;

namespace Esf.Api.Mcp;

/// <summary>
/// Enderecos publicos do servidor MCP e do login OAuth. Vem de Mcp:PublicUrl quando definido (atras do proxy, o pedido
/// chega em http e com outro endereco); senao, do proprio pedido.
/// </summary>
public sealed class McpUrls
{
    private McpUrls(string baseUrl, string frontendUrl)
    {
        Base = baseUrl;
        Frontend = frontendUrl;
    }

    /// <summary>Endereco da API sem barra no fim (emissor do OAuth).</summary>
    public string Base { get; }

    /// <summary>Endereco do site sem barra no fim.</summary>
    public string Frontend { get; }

    public string Mcp => Base + McpSetup.Path;
    public string Issuer => Base;
    public string ResourceMetadata => Base + "/.well-known/oauth-protected-resource" + McpSetup.Path;
    public string AuthorizationEndpoint => Frontend + "/autorizar";
    public string TokenEndpoint => Base + "/oauth/token";
    public string RegistrationEndpoint => Base + "/oauth/register";

    public static McpUrls From(McpOptions options, HttpRequest? request, IConfiguration? configuration = null)
    {
        var baseUrl = !string.IsNullOrWhiteSpace(options.PublicUrl)
            ? WithoutMcpPath(options.PublicUrl)
            : request is null
                ? "http://localhost"
                : $"{request.Scheme}://{request.Host}{request.PathBase}".TrimEnd('/');

        var frontend = !string.IsNullOrWhiteSpace(options.FrontendUrl)
            ? options.FrontendUrl.TrimEnd('/')
            : configuration?.GetSection("Cors:AllowedOrigins").Get<string[]>()?.FirstOrDefault(o => !string.IsNullOrWhiteSpace(o))?.TrimEnd('/')
              ?? baseUrl;
        return new McpUrls(baseUrl, frontend);
    }

    /// <summary>Mesmo endereco, sem barra no fim (o cliente pode mandar o "resource" com ou sem).</summary>
    public static string Normalize(string url) => url.Trim().TrimEnd('/');

    private static string WithoutMcpPath(string publicUrl)
    {
        var url = Normalize(publicUrl);
        return url.EndsWith(McpSetup.Path, StringComparison.OrdinalIgnoreCase) ? url[..^McpSetup.Path.Length] : url;
    }
}
