namespace Esf.Api.Common;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "esf-plataforma";
    public string Audience { get; set; } = "esf-plataforma-web";
    public string Key { get; set; } = string.Empty;
    public int ExpiresMinutes { get; set; } = 720;

    /// <summary>
    /// Chaves que estao (ou ja estiveram) no repositorio: com elas, quem le o codigo cria um token valido de qualquer
    /// perfil e nucleo. Servem so no ambiente de desenvolvimento.
    /// </summary>
    private static readonly HashSet<string> PublicKeys = new(StringComparer.Ordinal)
    {
        "troque-esta-chave-em-producao-com-no-minimo-32-caracteres",
        "chave-so-para-desenvolvimento-local-nunca-use-em-producao"
    };

    /// <summary>Motivo para a API nao subir com esta chave, ou null se ela serve.</summary>
    public static string? KeyProblem(string? key, bool isDevelopment)
    {
        if (string.IsNullOrEmpty(key) || key.Length < 32)
            return "Jwt:Key nao configurada ou com menos de 32 caracteres. Defina a variavel de ambiente Jwt__Key.";
        if (!isDevelopment && PublicKeys.Contains(key))
            return "Jwt:Key e uma chave de exemplo que esta no repositorio. Defina a variavel de ambiente Jwt__Key com um valor proprio.";
        return null;
    }
}

/// <summary>Servidor MCP (/mcp): IAs conectadas por chave de acesso (ver AiKeyAuthentication).</summary>
public class McpOptions
{
    public const string SectionName = "Mcp";

    /// <summary>Desligado, o /mcp nao existe e nao da para criar chave.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Validade de uma chave nova, em dias.</summary>
    public int KeyLifetimeDays { get; set; } = 90;

    /// <summary>
    /// Endereco publico do /mcp (vazio: o da propria API, pelo pedido). Tambem e a base do login OAuth (emissor e
    /// rotas /oauth): atras de um proxy que troca https por http, defina sempre.
    /// </summary>
    public string? PublicUrl { get; set; }

    /// <summary>
    /// Endereco do site (onde fica a tela /autorizar do OAuth). Vazio: a primeira origem de Cors:AllowedOrigins ou,
    /// sem ela, o mesmo da API (site e API no mesmo endereco, como no Docker).
    /// </summary>
    public string? FrontendUrl { get; set; }

    /// <summary>
    /// Para onde os aplicativos de IA podem pedir para voltar depois do Autorizar (comeco do endereco). Enderecos
    /// locais (http://localhost, 127.0.0.1), usados por aplicativos instalados como o Claude Code, valem sempre.
    /// </summary>
    public string[] OAuthRedirectPrefixes { get; set; } =
    {
        "https://claude.ai/api/mcp/auth_callback",
        "https://claude.com/api/mcp/auth_callback",
        "https://chatgpt.com/connector",
        "https://vscode.dev/redirect",
        "cursor://anysphere.cursor-mcp/"
    };

    /// <summary>Validade do token de acesso de uma conexao OAuth, em minutos (o aplicativo renova sozinho).</summary>
    public int AccessTokenMinutes { get; set; } = 60;

    /// <summary>Limite de pedidos por chave (Program.cs).</summary>
    public const string RateLimitPolicy = "mcp";

    /// <summary>Limite de pedidos por endereco nas rotas publicas do OAuth (registro e token).</summary>
    public const string OAuthRateLimitPolicy = "oauth";

    /// <summary>CORS das rotas publicas do MCP e do OAuth (qualquer origem: o acesso e por token, nunca por cookie).</summary>
    public const string PublicCorsPolicy = "mcp-publico";

    /// <summary>Chaves que ainda valem, por pessoa.</summary>
    public const int MaxActiveKeysPerUser = 10;
}

public class StorageOptions
{
    public const string SectionName = "Storage";

    public string UploadsPath { get; set; } = "App_Data/uploads";
    public int MaxFileSizeMb { get; set; } = 15;
}

/// <summary>
/// Google Drive: a chave (JSON) da conta de servico com que a plataforma entra no Drive dos nucleos (variavel
/// GoogleDrive__ServiceAccountJson). Vazia: a ligacao com o Drive fica indisponivel em Configuracoes.
/// </summary>
public class GoogleDriveOptions
{
    public const string SectionName = "GoogleDrive";

    public string? ServiceAccountJson { get; set; }
}

public class SeedOptions
{
    public const string SectionName = "Seed";

    public bool Enabled { get; set; } = true;
    public string DemoPassword { get; set; } = "Esf@2026";
}

/// <summary>
/// Conta inicial da gestao nacional, criada na subida do servidor quando ainda nao existe nenhuma (variaveis
/// Nacional__AdminEmail e Nacional__AdminPassword). Se o e-mail ja for de um acesso de nucleo, ele ganha a permissao.
/// </summary>
public class NationalOptions
{
    public const string SectionName = "Nacional";

    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }
    public string AdminName { get; set; } = "Gestão nacional";
}
