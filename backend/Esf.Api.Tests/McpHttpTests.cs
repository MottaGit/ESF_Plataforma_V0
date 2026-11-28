using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.RateLimiting;
using Esf.Api.Common;
using Esf.Api.Data;
using Esf.Api.Domain;
using Esf.Api.Dtos;
using Esf.Api.Mcp;
using Esf.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.WebUtilities;
using ModelContextProtocol.Authentication;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Esf.Api.Tests;

/// <summary>
/// O /mcp de ponta a ponta, em HTTP (servidor de teste em memoria): login pela chave de IA, a politica que recusa o
/// resto, o cliente MCP oficial listando e chamando ferramentas e a ferramenta vendo o nucleo e o nome da chave.
/// Pega o que os testes das ferramentas nao pegam: servico que falta no pedido, claims que nao chegam, JSON.
/// </summary>
public class McpHttpTests
{
    /// <summary>Porta livre agora (o endereco publico do OAuth precisa ser conhecido antes de subir).</summary>
    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>A parte da API que o /mcp e o login OAuth usam, montada como no Program.cs, sobre o banco do teste.</summary>
    private static async Task<WebApplication> StartAsync(TwoNucleos f)
    {
        var builder = WebApplication.CreateBuilder();
        // Kestrel de verdade, numa porta livre: o mesmo servidor da API (o de teste em memoria escreve JSON de outro jeito).
        var address = $"http://127.0.0.1:{FreePort()}";
        builder.WebHost.UseUrls(address);
        var services = builder.Services;
        services.Configure<McpOptions>(options => options.PublicUrl = address + McpSetup.Path);

        services.AddHttpContextAccessor();
        services.AddScoped<CurrentUserOverride>();
        services.AddScoped<ICurrentUser>(provider => provider.GetRequiredService<CurrentUserOverride>().User
                                                     ?? new CurrentUser(provider.GetRequiredService<IHttpContextAccessor>()));
        services.AddScoped(provider => new EsfDbContext(
            new DbContextOptionsBuilder<EsfDbContext>(f.Options).AddInterceptors(new AuditInterceptor()).Options,
            provider.GetRequiredService<ICurrentUser>()));
        services.Configure<StorageOptions>(_ => { });
        services.AddScoped<FileStorageService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<ActivityCommentService>();
        services.AddScoped<ProjectService>();
        services.AddScoped<ActivityService>();
        services.AddScoped<ProjectUpdateService>();
        services.AddScoped<IndicatorService>();
        services.AddScoped<ProjectHoursService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<SearchService>();
        services.AddScoped<OAuthService>();

        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, AiKeyAuthenticationHandler>(AiKeyAuthentication.Scheme, null);
        services.AddAuthorization(AiKeyAuthentication.AddMcpPolicy);
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(McpOptions.RateLimitPolicy, _ => RateLimitPartition.GetNoLimiter("teste"));
            options.AddPolicy(McpOptions.OAuthRateLimitPolicy, _ => RateLimitPartition.GetNoLimiter("teste"));
        });
        services.AddCors(McpSetup.AddPublicCorsPolicy);
        services.AddEsfMcp();

        var app = builder.Build();
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapEsfMcp();
        app.MapEsfOAuth();
        await app.StartAsync();
        return app;
    }

    private static async Task<string> CreateKeyAsync(TwoNucleos f, Nucleo nucleo, AiKeyScope scope)
    {
        await using var db = f.Context(nucleo.Admin);
        var service = new AiAccessKeyService(db, nucleo.Admin, Options.Create(new McpOptions()));
        return (await service.CreateAsync(new CreateAiKeyRequest { Name = "Claude de teste", Scope = scope })).Token;
    }

    /// <summary>Endereco em que o Kestrel do teste esta ouvindo.</summary>
    private static Uri Address(WebApplication app) =>
        new(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First());

    private static HttpClient Http(WebApplication app) => new() { BaseAddress = Address(app) };

    private static Task<McpClient> ConnectAsync(WebApplication app, string token)
    {
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(Address(app), "/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" }
        }, Http(app), ownsHttpClient: true);
        return McpClient.CreateAsync(transport);
    }

    private static string Text(CallToolResult result) =>
        string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    /// <summary>
    /// O caminho de um aplicativo como o claude.ai, com o cliente MCP oficial: o 401 aponta os metadados, o cliente
    /// se registra sozinho, abre a tela Autorizar (aqui, a decisao da pessoa vai direto ao servico), troca o codigo
    /// pelo token com PKCE e chama as ferramentas. O que a IA gravar fica no historico com o nome do aplicativo.
    /// </summary>
    [Fact]
    public async Task AppConnectsThroughOAuthLikeClaudeAi()
    {
        var f = await TwoNucleos.CreateAsync();
        await using var app = await StartAsync(f);
        var options = app.Services.GetRequiredService<IOptions<McpOptions>>();
        var urls = McpUrls.From(options.Value, null, app.Configuration);
        var authorizations = 0;

        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(urls.Mcp),
            TransportMode = HttpTransportMode.StreamableHttp,
            OAuth = new ClientOAuthOptions
            {
                RedirectUri = new Uri("http://localhost:7777/callback"),
                DynamicClientRegistration = new DynamicClientRegistrationOptions { ClientName = "Cliente de teste" },
                AuthorizationCallbackHandler = async (context, _) =>
                {
                    authorizations++;
                    // A pessoa iria para a tela /autorizar do site.
                    Assert.Equal(urls.AuthorizationEndpoint, context.AuthorizationUri.GetLeftPart(UriPartial.Path));
                    var query = QueryHelpers.ParseQuery(context.AuthorizationUri.Query);
                    await using var db = f.Context(f.A.Admin);
                    var decision = await new OAuthService(db, f.A.Admin, options).DecideAsync(new OAuthDecisionRequest
                    {
                        ResponseType = query["response_type"],
                        ClientId = query["client_id"],
                        RedirectUri = query["redirect_uri"],
                        State = query["state"],
                        CodeChallenge = query["code_challenge"],
                        CodeChallengeMethod = query["code_challenge_method"],
                        Scope = query["scope"],
                        Resource = query["resource"],
                        Approve = true,
                        GrantedScope = AiKeyScope.LeituraEscrita
                    }, urls);
                    var back = QueryHelpers.ParseQuery(new Uri(decision.RedirectTo).Query);
                    return new AuthorizationResult { Code = back["code"], State = back["state"], Iss = back["iss"] };
                }
            }
        }, Http(app), ownsHttpClient: true);

        await using var client = await McpClient.CreateAsync(transport);
        Assert.Equal(1, authorizations);

        var me = JsonDocument.Parse(Text(await client.CallToolAsync("quem_sou_eu"))).RootElement;
        Assert.Equal("Nucleo A", me.GetProperty("nucleo").GetString());
        Assert.True(me.GetProperty("podeGravar").GetBoolean());
        Assert.Equal("Cliente de teste", me.GetProperty("chave").GetString());

        var created = await client.CallToolAsync("criar_tarefa", new Dictionary<string, object?>
        {
            ["projetoId"] = f.A.ProjectId,
            ["titulo"] = "Tarefa pelo conector"
        });
        Assert.NotEqual(true, created.IsError);
        var taskId = Guid.Parse(JsonDocument.Parse(Text(created)).RootElement.GetProperty("id").GetString()!);

        await using var system = f.SystemContext();
        Assert.Equal("Cliente de teste", (await system.AuditEntries.FirstAsync(e => e.EntityId == taskId)).Via);
        var connection = await system.AiAccessKeys.SingleAsync(k => k.Kind == AiKeyKind.OAuth);
        Assert.Equal(f.A.AdminUserId, connection.UserId);
        Assert.NotNull(connection.LastUsedAt);
    }

    [Fact]
    public async Task DiscoveryDocumentsPointToTheLogin()
    {
        var f = await TwoNucleos.CreateAsync();
        await using var app = await StartAsync(f);
        using var http = Http(app);
        var urls = McpUrls.From(app.Services.GetRequiredService<IOptions<McpOptions>>().Value, null, app.Configuration);

        // Sem token, o /mcp diz onde estao os metadados.
        using (var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
               { Content = new StringContent("{}", MediaTypeHeaderValue.Parse("application/json")) })
        {
            var response = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Contains($"resource_metadata=\"{urls.ResourceMetadata}\"", response.Headers.WwwAuthenticate.ToString());
        }

        var resource = JsonDocument.Parse(await http.GetStringAsync("/.well-known/oauth-protected-resource/mcp")).RootElement;
        Assert.Equal(urls.Mcp, resource.GetProperty("resource").GetString());
        Assert.Equal(urls.Issuer, resource.GetProperty("authorization_servers")[0].GetString());

        var server = JsonDocument.Parse(await http.GetStringAsync("/.well-known/oauth-authorization-server")).RootElement;
        Assert.Equal(urls.Issuer, server.GetProperty("issuer").GetString());
        Assert.Equal(urls.AuthorizationEndpoint, server.GetProperty("authorization_endpoint").GetString());
        Assert.Equal("S256", server.GetProperty("code_challenge_methods_supported")[0].GetString());
        Assert.True(server.GetProperty("authorization_response_iss_parameter_supported").GetBoolean());

        // Registro com endereco de volta desconhecido: recusado no formato do RFC 7591.
        var refused = await http.PostAsJsonAsync("/oauth/register",
            new { redirect_uris = new[] { "https://golpe.com/callback" }, client_name = "Golpe" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("invalid_redirect_uri",
            JsonDocument.Parse(await refused.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());

        // Token com codigo inventado: erro do OAuth, sem cache.
        var token = await http.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["code"] = "inventado", ["client_id"] = "x", ["code_verifier"] = new string('a', 43)
        }));
        Assert.Equal(HttpStatusCode.BadRequest, token.StatusCode);
        Assert.Equal("no-store", token.Headers.CacheControl?.ToString());
        Assert.Equal("invalid_grant",
            JsonDocument.Parse(await token.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
    }

    [Fact]
    public async Task AiKeyListsAndCallsToolsAsItsOwner()
    {
        var f = await TwoNucleos.CreateAsync();
        var token = await CreateKeyAsync(f, f.A, AiKeyScope.LeituraEscrita);
        await using var app = await StartAsync(f);
        await using var client = await ConnectAsync(app, token);

        var tools = (await client.ListToolsAsync()).Select(t => t.Name).ToList();
        Assert.Contains("listar_projetos", tools);
        Assert.Contains("criar_tarefa", tools);

        var projects = await client.CallToolAsync("listar_projetos");
        Assert.NotEqual(true, projects.IsError);
        var list = JsonDocument.Parse(Text(projects)).RootElement;
        Assert.Equal(f.A.ProjectId.ToString(), Assert.Single(list.EnumerateArray()).GetProperty("id").GetString());
        // Enums como texto, como na API.
        Assert.Equal("EmAndamento", list[0].GetProperty("situacao").GetString());

        var me = JsonDocument.Parse(Text(await client.CallToolAsync("quem_sou_eu"))).RootElement;
        Assert.Equal("Nucleo A", me.GetProperty("nucleo").GetString());
        Assert.True(me.GetProperty("podeGravar").GetBoolean());

        // Projeto de outro nucleo: erro da ferramenta, com a mensagem em portugues.
        var other = await client.CallToolAsync("ver_projeto", new Dictionary<string, object?> { ["projetoId"] = f.B.ProjectId });
        Assert.True(other.IsError);
        Assert.Contains("Projeto não encontrado.", Text(other));

        var created = await client.CallToolAsync("criar_tarefa", new Dictionary<string, object?>
        {
            ["projetoId"] = f.A.ProjectId,
            ["titulo"] = "Tarefa pela IA"
        });
        Assert.NotEqual(true, created.IsError);
        var taskId = Guid.Parse(JsonDocument.Parse(Text(created)).RootElement.GetProperty("id").GetString()!);

        await using var db = f.SystemContext();
        var entry = await db.AuditEntries.FirstAsync(e => e.EntityId == taskId);
        Assert.Equal(f.A.AdminUserId, entry.UserId);
        Assert.Equal("Claude de teste", entry.Via);
        Assert.Equal(f.A.OrganizationId, entry.OrganizationId);
    }

    /// <summary>
    /// Pedidos soltos, sem sessao (como o smoke do CI e clientes simples fazem): o servidor sem estado responde cada
    /// um sozinho, em JSON ou num evento SSE.
    /// </summary>
    [Fact]
    public async Task PlainJsonRpcRequestsWorkWithoutSession()
    {
        var f = await TwoNucleos.CreateAsync();
        var token = await CreateKeyAsync(f, f.A, AiKeyScope.Leitura);
        await using var app = await StartAsync(f);
        using var http = Http(app);

        async Task<JsonElement> SendAsync(string body, string? version = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
            {
                Content = new StringContent(body, MediaTypeHeaderValue.Parse("application/json"))
            };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (version is not null) request.Headers.Add("MCP-Protocol-Version", version);
            var response = await http.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            // Evento SSE: o JSON vem na linha "data:".
            var json = text.Split('\n').Select(line => line.Trim()).LastOrDefault(line => line.StartsWith("data:"))?[5..] ?? text;
            return JsonDocument.Parse(json).RootElement;
        }

        var init = await SendAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"smoke","version":"1"}}}""");
        var version = init.GetProperty("result").GetProperty("protocolVersion").GetString();

        var list = await SendAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""", version);
        Assert.Contains(list.GetProperty("result").GetProperty("tools").EnumerateArray(),
            tool => tool.GetProperty("name").GetString() == "ver_projeto");

        var call = await SendAsync(
            """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"ver_projeto","arguments":{"projetoId":"""
            + $"\"{f.A.ProjectId}\"" + "}}}", version);
        var result = call.GetProperty("result");
        Assert.False(result.TryGetProperty("isError", out var isError) && isError.GetBoolean());
        var detail = result.GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.Contains("Projeto a", detail);
        Assert.DoesNotContain("voluntario.a@teste.org", detail);
    }

    [Fact]
    public async Task ReadOnlyKeyCannotWrite()
    {
        var f = await TwoNucleos.CreateAsync();
        var token = await CreateKeyAsync(f, f.A, AiKeyScope.Leitura);
        await using var app = await StartAsync(f);
        await using var client = await ConnectAsync(app, token);

        var result = await client.CallToolAsync("criar_tarefa", new Dictionary<string, object?>
        {
            ["projetoId"] = f.A.ProjectId,
            ["titulo"] = "Nao pode"
        });
        Assert.True(result.IsError);
        Assert.Contains("só permite consultar", Text(result));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("esf_chave-que-nao-existe")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.um.jwt")]
    public async Task WithoutAValidKeyTheServerAnswers401(string? token)
    {
        var f = await TwoNucleos.CreateAsync();
        await using var app = await StartAsync(f);
        using var http = Http(app);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", MediaTypeHeaderValue.Parse("application/json"))
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Bearer", response.Headers.WwwAuthenticate.ToString());
        Assert.Contains("Conectar uma IA", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task RevokedKeyStopsAtTheNextRequest()
    {
        var f = await TwoNucleos.CreateAsync();
        var token = await CreateKeyAsync(f, f.A, AiKeyScope.Leitura);
        await using var app = await StartAsync(f);
        await using var client = await ConnectAsync(app, token);
        Assert.NotEqual(true, (await client.CallToolAsync("quem_sou_eu")).IsError);

        await using (var db = f.SystemContext())
        {
            var key = await db.AiAccessKeys.FirstAsync(k => k.TokenHash == AiKeyAuthentication.Hash(token));
            key.RevokedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAnyAsync<Exception>(() => client.CallToolAsync("quem_sou_eu").AsTask());
    }
}
