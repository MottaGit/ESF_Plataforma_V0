using System.Security.Claims;
using Esf.Api.Common;
using Esf.Api.Domain;
using ModelContextProtocol;

namespace Esf.Api.Mcp;

/// <summary>O que a chave usada no pedido ao /mcp deixa fazer (lido das claims do AiKeyAuthentication).</summary>
public sealed class McpAccess
{
    public bool CanWrite { get; init; }

    /// <summary>Nome da chave (ex.: "Claude do notebook").</summary>
    public string KeyName { get; init; } = string.Empty;

    public static McpAccess From(ClaimsPrincipal? principal) => new()
    {
        CanWrite = principal?.FindFirst(AiKeyAuthentication.ScopeClaim)?.Value == nameof(AiKeyScope.LeituraEscrita),
        KeyName = principal?.FindFirst(AiKeyAuthentication.KeyNameClaim)?.Value ?? string.Empty
    };

    /// <summary>Ferramenta que grava: so com chave de "consultar e gravar".</summary>
    public void RequireWrite()
    {
        if (!CanWrite)
            throw new McpException("Esta chave só permite consultar. Para gravar, a pessoa precisa criar uma chave " +
                                   "\"Consultar e gravar\" em Configurações › Conectar uma IA.");
    }
}

/// <summary>Erros de negocio (AppException) chegam a IA com a mensagem em portugues, como na tela.</summary>
internal static class McpRun
{
    public static async Task<T> Do<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (AppException error)
        {
            throw new McpException(error.Message);
        }
    }

    /// <summary>As mesmas regras dos atributos do formulario que a tela manda (a API confere no controller).</summary>
    public static T Valid<T>(T request) where T : class
    {
        var results = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        var context = new System.ComponentModel.DataAnnotations.ValidationContext(request);
        if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(request, context, results, validateAllProperties: true))
            throw new McpException(results[0].ErrorMessage ?? "Algum campo veio num formato que não foi reconhecido.");
        return request;
    }
}
