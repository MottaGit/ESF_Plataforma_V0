using Esf.Api.Common;
using Esf.Api.Dtos;
using Esf.Api.Mcp;
using Esf.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Esf.Api.Controllers;

/// <summary>
/// Tela /autorizar: a pessoa logada ve qual aplicativo de IA quer se conectar e autoriza ou recusa (OAuth). As rotas
/// do protocolo (metadados, registro, token) ficam em Mcp/OAuthEndpoints.cs.
/// </summary>
[ApiController]
[Authorize]
[Route("api/oauth/authorization")]
public class OAuthController : ControllerBase
{
    private readonly OAuthService _oauth;
    private readonly McpOptions _options;
    private readonly IConfiguration _configuration;

    public OAuthController(OAuthService oauth, IOptions<McpOptions> options, IConfiguration configuration)
    {
        _oauth = oauth;
        _options = options.Value;
        _configuration = configuration;
    }

    /// <summary>Confere o pedido do aplicativo e diz o que mostrar na tela.</summary>
    [HttpPost("check")]
    public Task<OAuthAuthorizationInfoDto> Check(OAuthAuthorizationRequest request) =>
        _oauth.CheckAsync(request, Urls());

    /// <summary>Autoriza (com o que a IA pode fazer) ou recusa; devolve o endereco de volta ao aplicativo.</summary>
    [HttpPost]
    public Task<OAuthRedirectDto> Decide(OAuthDecisionRequest request) => _oauth.DecideAsync(request, Urls());

    private McpUrls Urls() => McpUrls.From(_options, Request, _configuration);
}
