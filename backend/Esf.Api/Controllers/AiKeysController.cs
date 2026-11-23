using Esf.Api.Common;
using Esf.Api.Dtos;
using Esf.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Esf.Api.Controllers;

/// <summary>Configuracoes › Conectar uma IA: chaves de acesso para o servidor MCP (/mcp).</summary>
[ApiController]
[Authorize]
[Route("api/ai-keys")]
public class AiKeysController : ControllerBase
{
    private readonly AiAccessKeyService _keys;
    private readonly McpOptions _options;

    public AiKeysController(AiAccessKeyService keys, IOptions<McpOptions> options)
    {
        _keys = keys;
        _options = options.Value;
    }

    /// <summary>As chaves de quem esta logado e o endereco do servidor MCP.</summary>
    [HttpGet]
    public async Task<AiKeysDto> Mine() => new(McpUrl(), _keys.KeyLifetimeDays, await _keys.ListMineAsync());

    /// <summary>Todas as chaves do nucleo (administrador).</summary>
    [HttpGet("nucleo")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<AiKeysDto> Nucleo() => new(McpUrl(), _keys.KeyLifetimeDays, await _keys.ListNucleoAsync());

    /// <summary>Cria uma chave; o codigo vem so nesta resposta.</summary>
    [HttpPost]
    public Task<CreatedAiKeyDto> Create(CreateAiKeyRequest request) => _keys.CreateAsync(request);

    /// <summary>Revoga: a IA para de entrar com esta chave no proximo pedido.</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Revoke(Guid id)
    {
        await _keys.RevokeAsync(id);
        return NoContent();
    }

    // Atras do proxy, o endereco do pedido pode nao ser o publico: Mcp__PublicUrl manda.
    private string McpUrl() => string.IsNullOrWhiteSpace(_options.PublicUrl)
        ? $"{Request.Scheme}://{Request.Host}{Request.PathBase}/mcp"
        : _options.PublicUrl.TrimEnd('/');
}
