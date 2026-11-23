using System.ComponentModel;
using Esf.Api.Common;
using Esf.Api.Data;
using Esf.Api.Domain;
using Esf.Api.Dtos;
using Esf.Api.Services;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;

namespace Esf.Api.Mcp;

/// <summary>
/// Ferramentas de consulta do servidor MCP. Cada uma chama o servico da tela, entao valem o nucleo e o perfil de quem
/// e dono da chave; nenhuma grava nada.
/// </summary>
[McpServerToolType]
public class McpReadTools
{
    private readonly EsfDbContext _db;
    private readonly ICurrentUser _user;
    private readonly McpAccess _access;
    private readonly ProjectService _projects;
    private readonly ActivityService _activities;
    private readonly ProjectUpdateService _updates;
    private readonly IndicatorService _indicators;
    private readonly ProjectHoursService _hours;
    private readonly DashboardService _dashboard;
    private readonly SearchService _search;

    public McpReadTools(EsfDbContext db, ICurrentUser user, McpAccess access, ProjectService projects,
        ActivityService activities, ProjectUpdateService updates, IndicatorService indicators, ProjectHoursService hours,
        DashboardService dashboard, SearchService search)
    {
        _db = db;
        _user = user;
        _access = access;
        _projects = projects;
        _activities = activities;
        _updates = updates;
        _indicators = indicators;
        _hours = hours;
        _dashboard = dashboard;
        _search = search;
    }

    [McpServerTool(Name = "quem_sou_eu", Title = "Quem sou eu", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Quem está conectado: nome, perfil (Administrador, Coordenador ou Usuario), núcleo e se esta chave " +
                 "permite gravar ou só consultar.")]
    public Task<QuemSouEuView> QuemSouEu() => McpRun.Do(async () =>
    {
        var me = _user.RequireId();
        var user = await _db.Users.Where(u => u.Id == me)
            .Select(u => new { Name = u.Volunteer != null ? u.Volunteer.Name : u.Name, u.VolunteerId })
            .FirstAsync();
        var nucleo = await _db.Organizations.Select(o => o.Name).FirstOrDefaultAsync() ?? "";
        return new QuemSouEuView(user.Name, _user.Role ?? UserRole.Usuario, nucleo, user.VolunteerId, _access.CanWrite,
            _access.KeyName);
    });

    [McpServerTool(Name = "buscar", Title = "Buscar", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Busca geral (como a busca do topo da tela), sem diferenciar acentos: projetos, tarefas, registros " +
                 "de andamento, programas e voluntários (só o nome). Use para achar o id de algo citado pelo nome.")]
    public Task<BuscaView> Buscar([Description("O que procurar (ao menos 2 letras).")] string texto) =>
        McpRun.Do(async () => BuscaView.From(await _search.SearchAsync(texto)));

    [McpServerTool(Name = "listar_projetos", Title = "Listar projetos", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Projetos do núcleo, com situação, progresso e último registro. Por padrão vêm só os não arquivados.")]
    public Task<List<ProjetoResumo>> ListarProjetos(
        [Description("Parte do nome do projeto.")] string? texto = null,
        [Description("Situação: Planejamento, EmAndamento, Pausado, Concluido ou Cancelado.")] ProjectStatus? situacao = null,
        [Description("Id do programa (veja em buscar).")] Guid? programaId = null,
        [Description("Só os projetos em que eu sou responsável ou estou na equipe.")] bool soMeus = false,
        [Description("Só os atrasados (passou da previsão de término).")] bool soAtrasados = false,
        [Description("Só os parados: em andamento e sem registro de andamento há mais de 30 dias.")] bool soParados = false,
        [Description("Incluir os arquivados.")] bool incluirArquivados = false) => McpRun.Do(async () =>
    {
        var query = new ProjectQuery
        {
            Search = texto,
            Status = situacao,
            ProgramId = programaId,
            OnlyLate = soAtrasados,
            OnlyStale = soParados,
            IncludeArchived = incluirArquivados
        };
        if (soMeus)
        {
            var me = _user.RequireId();
            query.MemberVolunteerId = await _db.Users.Where(u => u.Id == me).Select(u => u.VolunteerId).FirstOrDefaultAsync()
                                      ?? throw new AppException("Este acesso não está ligado a um voluntário, então não tem \"meus projetos\".");
        }
        return (await _projects.ListAsync(query)).Select(ProjetoResumo.From).ToList();
    });

    [McpServerTool(Name = "ver_projeto", Title = "Ver projeto", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Tudo de um projeto: dados, equipe (nomes), indicadores e tarefas.")]
    public Task<ProjetoDetalhe> VerProjeto([Description("Id do projeto.")] Guid projetoId) =>
        McpRun.Do(async () => ProjetoDetalhe.From(await _projects.GetDetailAsync(projetoId)));

    [McpServerTool(Name = "listar_tarefas_do_projeto", Title = "Tarefas do projeto", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Tarefas de um projeto, com situação, responsável, prazo e checklist.")]
    public Task<List<TarefaView>> ListarTarefasDoProjeto([Description("Id do projeto.")] Guid projetoId) =>
        McpRun.Do(async () => (await _activities.ListByProjectAsync(projetoId)).Select(TarefaView.From).ToList());

    [McpServerTool(Name = "minhas_proximas_tarefas", Title = "Minhas próximas tarefas", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Tarefas em aberto de quem está conectado, o prazo mais próximo primeiro.")]
    public Task<List<TarefaView>> MinhasProximasTarefas([Description("Quantas (até 50).")] int quantas = 10) =>
        McpRun.Do(async () => (await _activities.ListUpcomingForUserAsync(_user.RequireId(), Math.Clamp(quantas, 1, 50)))
            .Select(TarefaView.From).ToList());

    [McpServerTool(Name = "ver_tarefa", Title = "Ver tarefa", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Uma tarefa com checklist (com os ids dos itens), comentários e nomes dos anexos.")]
    public Task<TarefaDetalhe> VerTarefa([Description("Id da tarefa.")] Guid tarefaId) => McpRun.Do(async () =>
    {
        var activity = await FindActivityAsync(_activities, _db, tarefaId);
        return TarefaDetalhe.From(activity, await _activities.GetDetailsAsync(tarefaId));
    });

    [McpServerTool(Name = "ver_andamento", Title = "Registros de andamento", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Registros de andamento de um projeto (aba Andamento), do mais recente para o mais antigo, em páginas.")]
    public Task<PaginaRegistros> VerAndamento(
        [Description("Id do projeto.")] Guid projetoId,
        [Description("Quantos pular (para as próximas páginas).")] int pular = 0,
        [Description("Quantos trazer (até 50).")] int quantos = 10) => McpRun.Do(async () =>
    {
        var page = await _updates.ListByProjectAsync(projetoId, Math.Max(0, pular), Math.Clamp(quantos, 1, 50));
        return new PaginaRegistros(page.Total, page.Items.Select(RegistroView.From).ToList());
    });

    [McpServerTool(Name = "ver_indicadores", Title = "Indicadores do projeto", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Indicadores de um projeto. Valor vazio é \"não informado\", diferente de zero.")]
    public Task<List<IndicadorView>> VerIndicadores([Description("Id do projeto.")] Guid projetoId) =>
        McpRun.Do(async () => (await _indicators.ListByProjectAsync(projetoId)).Select(IndicadorView.From).ToList());

    [McpServerTool(Name = "ver_horas_do_projeto", Title = "Horas do projeto", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Horas lançadas no projeto: total, por pessoa e cada lançamento.")]
    public Task<HorasView> VerHorasDoProjeto([Description("Id do projeto.")] Guid projetoId) =>
        McpRun.Do(async () => HorasView.From(await _hours.ListAsync(projetoId)));

    [McpServerTool(Name = "resumo", Title = "Resumo (Início)", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("O que a tela Início mostra: minhas tarefas e projetos, tarefas atrasadas e bloqueadas do núcleo, " +
                 "projetos parados e voluntários sem tarefa.")]
    public Task<ResumoView> Resumo() =>
        McpRun.Do(async () => ResumoView.From(await _dashboard.GetAsync(_user.RequireId())));

    /// <summary>A tarefa como a tela mostra (o servico lista por projeto).</summary>
    internal static async Task<ActivityDto> FindActivityAsync(ActivityService activities, EsfDbContext db, Guid id)
    {
        var projectId = await db.Activities.Where(a => a.Id == id).Select(a => (Guid?)a.ProjectId).FirstOrDefaultAsync()
                        ?? throw AppException.NotFound("Tarefa", feminine: true);
        return (await activities.ListByProjectAsync(projectId)).First(a => a.Id == id);
    }
}
