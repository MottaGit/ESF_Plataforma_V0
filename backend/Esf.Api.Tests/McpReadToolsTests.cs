using System.Text.Json;
using Esf.Api.Common;
using Esf.Api.Data;
using Esf.Api.Domain;
using Esf.Api.Mcp;
using Esf.Api.Services;
using Microsoft.Extensions.Options;
using ModelContextProtocol;

namespace Esf.Api.Tests;

/// <summary>
/// Ferramentas de consulta do servidor MCP: valem o nucleo e o perfil da dona da chave, erros chegam em portugues e
/// nada de dado pessoal sai (de voluntario, so o nome).
/// </summary>
public class McpReadToolsTests
{
    /// <summary>As ferramentas montadas como no pedido ao /mcp (servicos da tela com o contexto de quem esta conectado).</summary>
    internal static McpReadTools ReadTools(EsfDbContext db, ICurrentUser user, bool canWrite = false)
    {
        var notifications = new NotificationService(db, user);
        var comments = new ActivityCommentService(db, user, notifications);
        return new McpReadTools(db, user, new McpAccess { CanWrite = canWrite, KeyName = "Claude de teste" },
            new ProjectService(db, notifications), new ActivityService(db, notifications, comments),
            new ProjectUpdateService(db, new FileStorageService(db, Options.Create(new StorageOptions())), user),
            new IndicatorService(db), new ProjectHoursService(db, user), new DashboardService(db), new SearchService(db));
    }

    [Fact]
    public async Task ToolsSeeOnlyTheKeyOwnersNucleo()
    {
        var f = await TwoNucleos.CreateAsync();
        await using var db = f.Context(f.A.Admin);
        var tools = ReadTools(db, f.A.Admin);

        var project = Assert.Single(await tools.ListarProjetos());
        Assert.Equal(f.A.ProjectId, project.Id);

        var error = await Assert.ThrowsAsync<McpException>(() => tools.VerProjeto(f.B.ProjectId));
        Assert.Equal("Projeto não encontrado.", error.Message);
        await Assert.ThrowsAsync<McpException>(() => tools.VerTarefa(f.B.ActivityId));
        await Assert.ThrowsAsync<McpException>(() => tools.VerAndamento(f.B.ProjectId));
        await Assert.ThrowsAsync<McpException>(() => tools.ListarTarefasDoProjeto(f.B.ProjectId));
        await Assert.ThrowsAsync<McpException>(() => tools.VerHorasDoProjeto(f.B.ProjectId));
    }

    [Fact]
    public async Task ProjectDetailsBringTheTeamByNameOnly()
    {
        var f = await TwoNucleos.CreateAsync();
        await using var db = f.Context(f.A.Admin);
        var tools = ReadTools(db, f.A.Admin);

        var detail = await tools.VerProjeto(f.A.ProjectId);
        Assert.Equal("Voluntario a", Assert.Single(detail.Equipe).Nome);
        Assert.Equal(f.A.ActivityId, Assert.Single(detail.Tarefas).Id);
        Assert.Equal("Familias atendidas", Assert.Single(detail.Indicadores).Nome);

        // O e-mail do voluntario esta no DTO da tela, mas nao sai pelo MCP.
        var json = JsonSerializer.Serialize(detail);
        Assert.DoesNotContain("voluntario.a@teste.org", json);
    }

    [Fact]
    public async Task TaskDetailsProgressNotesAndWhoAmI()
    {
        var f = await TwoNucleos.CreateAsync();
        await using var db = f.Context(f.A.Admin);
        var tools = ReadTools(db, f.A.Admin, canWrite: true);

        var task = await tools.VerTarefa(f.A.ActivityId);
        Assert.Equal("Tarefa a", task.Tarefa.Titulo);
        Assert.True(task.Tarefa.Atrasada);
        Assert.Equal("Item a", Assert.Single(task.Checklist).Texto);
        Assert.Equal("Comentario a", Assert.Single(task.Comentarios).Texto);

        var notes = await tools.VerAndamento(f.A.ProjectId);
        Assert.Equal(1, notes.Total);
        // O texto formatado chega como texto simples.
        Assert.Equal("Registro a", Assert.Single(notes.Registros).Texto);

        var mine = Assert.Single(await tools.MinhasProximasTarefas());
        Assert.Equal(f.A.ActivityId, mine.Id);
        Assert.Equal(f.A.ProjectId, Assert.Single(await tools.ListarProjetos(soMeus: true)).Id);

        var me = await tools.QuemSouEu();
        Assert.Equal("Voluntario a", me.Nome);
        Assert.Equal(UserRole.Administrador, me.Perfil);
        Assert.Equal("Nucleo A", me.Nucleo);
        Assert.True(me.PodeGravar);
        Assert.Equal("Claude de teste", me.Chave);

        Assert.Equal(1, (await tools.Resumo()).TarefasAtrasadasNoNucleo);
        Assert.Equal(1m, Assert.Single(await tools.VerIndicadores(f.A.ProjectId)).Valor);
        Assert.Equal(0m, (await tools.VerHorasDoProjeto(f.A.ProjectId)).Total);
    }

    [PostgresFact]
    public async Task SearchFindsByNameWithoutAccents()
    {
        var f = await TwoNucleos.CreateAsync();
        await using var db = f.Context(f.A.Admin);
        var result = await ReadTools(db, f.A.Admin).Buscar("tarefa");
        Assert.Equal(f.A.ActivityId, Assert.Single(result.Tarefas).Id);
    }
}
