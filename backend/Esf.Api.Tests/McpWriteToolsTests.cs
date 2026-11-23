using System.Reflection;
using Esf.Api.Common;
using Esf.Api.Controllers;
using Esf.Api.Data;
using Esf.Api.Domain;
using Esf.Api.Domain.Entities;
using Esf.Api.Mcp;
using Esf.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ModelContextProtocol;

namespace Esf.Api.Tests;

/// <summary>
/// Ferramentas do MCP que gravam: so com chave de "consultar e gravar", com as regras da tela, so no nucleo da dona da
/// chave e com "via IA" no historico.
/// </summary>
public class McpWriteToolsTests
{
    private const string KeyName = "Claude de teste";

    internal static McpWriteTools WriteTools(EsfDbContext db, ICurrentUser user, bool canWrite = true)
    {
        var notifications = new NotificationService(db, user);
        var comments = new ActivityCommentService(db, user, notifications);
        return new McpWriteTools(db, user, new McpAccess { CanWrite = canWrite, KeyName = KeyName },
            new ActivityService(db, notifications, comments), comments,
            new ProjectUpdateService(db, new FileStorageService(db, Options.Create(new StorageOptions())), user),
            new IndicatorService(db), new ProjectHoursService(db, user));
    }

    /// <summary>O administrador do nucleo agindo por uma IA (como o CurrentUser monta a partir da chave).</summary>
    private static TestUser ViaAi(Nucleo nucleo) => new()
    {
        Id = nucleo.AdminUserId,
        Name = "Admin",
        Role = UserRole.Administrador,
        OrganizationId = nucleo.OrganizationId,
        Via = KeyName
    };

    [Fact]
    public async Task CreatesAndUpdatesTasksWithViaAiInTheHistory()
    {
        var f = await TwoNucleos.CreateAsync();
        var ai = ViaAi(f.A);

        Guid taskId;
        await using (var db = f.AuditedContext(ai))
        {
            var tools = WriteTools(db, ai);
            var task = await tools.CriarTarefa(f.A.ProjectId, "Comprar cimento", prazo: Mapping.Today.AddDays(3),
                responsavelId: f.A.VolunteerId, urgente: true);
            taskId = task.Id;
            Assert.Equal(ActivityStatus.AFazer, task.Situacao);
            Assert.True(task.Urgente);
            Assert.Equal("Voluntario a", task.Responsavel);

            // So o que vier muda.
            var updated = await tools.AtualizarTarefa(taskId, titulo: "Comprar cimento e areia", semPrazo: true);
            Assert.Equal("Comprar cimento e areia", updated.Titulo);
            Assert.Null(updated.Prazo);
            Assert.True(updated.Urgente);
            Assert.Equal(f.A.VolunteerId, updated.ResponsavelId);

            var blocked = await tools.MudarSituacaoDaTarefa(taskId, ActivityStatus.Bloqueada, "Falta orçamento");
            Assert.Equal("Falta orçamento", blocked.Bloqueio);

            Assert.Equal("Pode deixar", (await tools.ComentarTarefa(taskId, "Pode deixar")).Texto);
        }

        await using (var db = f.Context(f.A.Admin))
        {
            var entries = await db.AuditEntries.Where(e => e.EntityId == taskId).ToListAsync();
            Assert.NotEmpty(entries);
            Assert.All(entries, e => Assert.Equal(KeyName, e.Via));
            Assert.All(entries, e => Assert.Equal(f.A.AdminUserId, e.UserId));

            // Na tela, o historico mostra o nome da chave.
            var page = await new AuditService(db).ListAsync(new Dtos.AuditQuery());
            Assert.Contains(page.Items, item => item.EntityId == taskId && item.Via == KeyName);
        }

        // Feito na tela: sem "via".
        await using (var db = f.AuditedContext(f.A.Admin))
        {
            var notifications = new NotificationService(db, f.A.Admin);
            await new ActivityService(db, notifications, new ActivityCommentService(db, f.A.Admin, notifications))
                .UpdateStatusAsync(taskId, ActivityStatus.EmAndamento);
        }
        await using (var db = f.Context(f.A.Admin))
        {
            var last = await db.AuditEntries.Where(e => e.EntityId == taskId).OrderByDescending(e => e.At).FirstAsync();
            Assert.Null(last.Via);
        }
    }

    [Fact]
    public async Task ProgressNotesHoursChecklistAndIndicators()
    {
        var f = await TwoNucleos.CreateAsync();
        var ai = ViaAi(f.A);
        await using var db = f.AuditedContext(ai);
        var tools = WriteTools(db, ai);

        var note = await tools.RegistrarAndamento(f.A.ProjectId, "Visita feita.\n\nMedimos o terreno.",
            ProjectUpdateKind.VisitaTecnica, horas: 3);
        Assert.Equal("Visita técnica", note.Tipo);
        Assert.Equal("Visita feita. Medimos o terreno.", note.Texto);
        var html = await db.ProjectUpdates.Where(u => u.Id == note.Id).Select(u => u.Text).FirstAsync();
        Assert.Equal("<p>Visita feita.</p><p>Medimos o terreno.</p>", html);

        // As horas do registro e as lancadas a parte (o administrador esta na equipe pelo voluntario dele).
        await tools.LancarHoras(f.A.ProjectId, 1.5m, oQueFez: "Planilha de compras");
        Assert.Equal(4.5m, await db.ProjectHourEntries.Where(h => h.ProjectId == f.A.ProjectId).SumAsync(h => h.Hours));

        var itemId = await db.ActivityChecklistItems.Where(i => i.ActivityId == f.A.ActivityId).Select(i => i.Id).FirstAsync();
        Assert.True((await tools.MarcarItemDoChecklist(itemId, true)).Feito);

        var indicatorId = await db.Indicators.Where(i => i.ProjectId == f.A.ProjectId).Select(i => i.Id).FirstAsync();
        var indicator = await tools.AtualizarValorDoIndicador(indicatorId, 12);
        Assert.Equal(12m, indicator.Valor);
        Assert.Equal("Familias atendidas", indicator.Nome);
        Assert.Null((await tools.AtualizarValorDoIndicador(indicatorId, null)).Valor);
    }

    [Fact]
    public async Task ReadOnlyKeysDoNotWriteAndOtherNucleosAreOutOfReach()
    {
        var f = await TwoNucleos.CreateAsync();
        var ai = ViaAi(f.A);
        await using var db = f.Context(ai);

        var readOnly = WriteTools(db, ai, canWrite: false);
        var error = await Assert.ThrowsAsync<McpException>(() => readOnly.CriarTarefa(f.A.ProjectId, "Nao pode"));
        Assert.Contains("só permite consultar", error.Message);
        await Assert.ThrowsAsync<McpException>(() => readOnly.RegistrarAndamento(f.A.ProjectId, "Nao pode"));
        Assert.Equal(1, await db.Activities.CountAsync());

        var tools = WriteTools(db, ai);
        await Assert.ThrowsAsync<McpException>(() => tools.CriarTarefa(f.B.ProjectId, "Outro nucleo"));
        await Assert.ThrowsAsync<McpException>(() => tools.MudarSituacaoDaTarefa(f.B.ActivityId, ActivityStatus.Concluida));
        await Assert.ThrowsAsync<McpException>(() => tools.ComentarTarefa(f.B.ActivityId, "Oi"));
        await Assert.ThrowsAsync<McpException>(() => tools.RegistrarAndamento(f.B.ProjectId, "Oi"));

        // As regras dos formularios da tela valem aqui tambem.
        var invalid = await Assert.ThrowsAsync<McpException>(() => tools.CriarTarefa(f.A.ProjectId, "Oi"));
        Assert.Equal("O título deve ter entre 3 e 200 caracteres.", invalid.Message);

        await using var system = f.SystemContext();
        Assert.Equal(ActivityStatus.AFazer, (await system.Activities.FirstAsync(a => a.Id == f.B.ActivityId)).Status);
    }

    /// <summary>
    /// As ferramentas que gravam nao conferem perfil porque as rotas da tela que elas espelham nao exigem. Se uma dessas
    /// rotas passar a exigir (ex.: so coordenacao), este teste falha: confira o perfil na ferramenta tambem.
    /// </summary>
    [Theory]
    [InlineData(typeof(ActivitiesController), nameof(ActivitiesController.Create))]
    [InlineData(typeof(ActivitiesController), nameof(ActivitiesController.Update))]
    [InlineData(typeof(ActivitiesController), nameof(ActivitiesController.UpdateStatus))]
    [InlineData(typeof(ActivitiesController), nameof(ActivitiesController.AddComment))]
    [InlineData(typeof(ActivitiesController), nameof(ActivitiesController.UpdateChecklistItem))]
    [InlineData(typeof(ProjectUpdatesController), nameof(ProjectUpdatesController.Create))]
    [InlineData(typeof(ProjectHoursController), nameof(ProjectHoursController.Create))]
    [InlineData(typeof(IndicatorsController), nameof(IndicatorsController.Update))]
    public void ScreenRoutesBehindWriteToolsRequireNoProfile(Type controller, string action)
    {
        var method = controller.GetMethod(action, BindingFlags.Public | BindingFlags.Instance)!;
        var policies = controller.GetCustomAttributes<AuthorizeAttribute>()
            .Concat(method.GetCustomAttributes<AuthorizeAttribute>())
            .Select(a => a.Policy)
            .Where(p => p is not null);
        Assert.Empty(policies);
    }
}
