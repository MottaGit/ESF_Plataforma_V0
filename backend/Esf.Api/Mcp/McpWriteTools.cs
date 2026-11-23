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
/// Ferramentas que gravam (so com chave de "consultar e gravar"). Chamam os mesmos servicos e com as mesmas regras das
/// rotas da tela; as rotas correspondentes nao exigem perfil (qualquer um do nucleo pode). Nenhuma exclui nada, e o
/// historico de alteracoes registra a pessoa "via IA".
/// </summary>
[McpServerToolType]
public class McpWriteTools
{
    private readonly EsfDbContext _db;
    private readonly ICurrentUser _user;
    private readonly McpAccess _access;
    private readonly ActivityService _activities;
    private readonly ActivityCommentService _comments;
    private readonly ProjectUpdateService _updates;
    private readonly IndicatorService _indicators;
    private readonly ProjectHoursService _hours;

    public McpWriteTools(EsfDbContext db, ICurrentUser user, McpAccess access, ActivityService activities,
        ActivityCommentService comments, ProjectUpdateService updates, IndicatorService indicators, ProjectHoursService hours)
    {
        _db = db;
        _user = user;
        _access = access;
        _activities = activities;
        _comments = comments;
        _updates = updates;
        _indicators = indicators;
        _hours = hours;
    }

    [McpServerTool(Name = "criar_tarefa", Title = "Criar tarefa", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Cria uma tarefa (comum, não visita) num projeto, como \"Não iniciada\".")]
    public Task<TarefaView> CriarTarefa(
        [Description("Id do projeto.")] Guid projetoId,
        [Description("Título (3 a 200 letras).")] string titulo,
        [Description("Descrição.")] string? descricao = null,
        [Description("Id do voluntário responsável (veja a equipe em ver_projeto).")] Guid? responsavelId = null,
        [Description("Prazo (AAAA-MM-DD).")] DateOnly? prazo = null,
        [Description("Urgente.")] bool urgente = false) => McpRun.Do(async () =>
    {
        _access.RequireWrite();
        var request = McpRun.Valid(new SaveActivityRequest
        {
            Title = titulo.Trim(),
            Description = descricao,
            AssignedVolunteerId = responsavelId,
            Status = ActivityStatus.AFazer,
            Priority = urgente ? ActivityPriority.Alta : ActivityPriority.Media,
            DueDate = prazo,
            Kind = ActivityKind.Tarefa
        });
        return TarefaView.From(await _activities.CreateAsync(projetoId, request));
    });

    [McpServerTool(Name = "atualizar_tarefa", Title = "Atualizar tarefa", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Muda título, descrição, responsável, prazo ou urgência de uma tarefa. Só o que vier informado muda. " +
                 "Para mudar a situação, use mudar_situacao_da_tarefa.")]
    public Task<TarefaView> AtualizarTarefa(
        [Description("Id da tarefa.")] Guid tarefaId,
        [Description("Título novo.")] string? titulo = null,
        [Description("Descrição nova.")] string? descricao = null,
        [Description("Id do voluntário responsável novo.")] Guid? responsavelId = null,
        [Description("Tirar o responsável.")] bool semResponsavel = false,
        [Description("Prazo novo (AAAA-MM-DD).")] DateOnly? prazo = null,
        [Description("Tirar o prazo.")] bool semPrazo = false,
        [Description("Urgente (true) ou normal (false).")] bool? urgente = null) => McpRun.Do(async () =>
    {
        _access.RequireWrite();
        var current = await McpReadTools.FindActivityAsync(_activities, _db, tarefaId);
        var request = McpRun.Valid(new SaveActivityRequest
        {
            Title = titulo?.Trim() ?? current.Title,
            Description = descricao ?? current.Description,
            AssignedVolunteerId = semResponsavel ? null : responsavelId ?? current.AssignedVolunteerId,
            Status = current.Status,
            Priority = urgente is { } urgent ? (urgent ? ActivityPriority.Alta : ActivityPriority.Media) : current.Priority,
            DueDate = semPrazo ? null : prazo ?? current.DueDate,
            BlockedReason = current.BlockedReason,
            Kind = current.Kind,
            VisitShift = current.VisitShift,
            VisitTime = current.VisitTime,
            CompanionVolunteerId = current.CompanionVolunteerId
        });
        return TarefaView.From(await _activities.UpdateAsync(tarefaId, request));
    });

    [McpServerTool(Name = "mudar_situacao_da_tarefa", Title = "Mudar situação da tarefa", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Muda a situação de uma tarefa: AFazer (\"Não iniciada\"), EmAndamento, Bloqueada (diga o que está " +
                 "travando) ou Concluida.")]
    public Task<TarefaView> MudarSituacaoDaTarefa(
        [Description("Id da tarefa.")] Guid tarefaId,
        [Description("Situação nova.")] ActivityStatus situacao,
        [Description("O que está travando (só para Bloqueada, até 300 letras).")] string? motivoDoBloqueio = null) => McpRun.Do(async () =>
    {
        _access.RequireWrite();
        McpRun.Valid(new UpdateActivityStatusRequest { Status = situacao, BlockedReason = motivoDoBloqueio });
        return TarefaView.From(await _activities.UpdateStatusAsync(tarefaId, situacao, motivoDoBloqueio));
    });

    [McpServerTool(Name = "comentar_tarefa", Title = "Comentar tarefa", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Escreve um comentário numa tarefa, em nome de quem está conectado.")]
    public Task<ComentarioView> ComentarTarefa(
        [Description("Id da tarefa.")] Guid tarefaId,
        [Description("Texto do comentário (até 2000 letras).")] string texto) => McpRun.Do(async () =>
    {
        _access.RequireWrite();
        var comment = await _comments.AddAsync(tarefaId, McpRun.Valid(new SaveCommentRequest { Text = texto.Trim() }));
        return new ComentarioView(comment.AuthorName, comment.Text, comment.CreatedAt);
    });

    [McpServerTool(Name = "marcar_item_do_checklist", Title = "Marcar item do checklist", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Marca ou desmarca um item do checklist de uma tarefa (os ids dos itens vêm em ver_tarefa).")]
    public Task<ChecklistView> MarcarItemDoChecklist(
        [Description("Id do item.")] Guid itemId,
        [Description("Feito (true) ou não (false).")] bool feito) => McpRun.Do(async () =>
    {
        _access.RequireWrite();
        var item = await _activities.UpdateChecklistItemAsync(itemId, new UpdateChecklistItemRequest { Done = feito });
        return new ChecklistView(item.Id, item.Text, item.Done);
    });

    [McpServerTool(Name = "registrar_andamento", Title = "Registrar andamento", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Publica um registro de andamento no projeto (aba Andamento), em nome de quem está conectado. Sem " +
                 "fotos (essas só pela tela). Horas, se informadas, viram um lançamento de horas de quem registra.")]
    public Task<RegistroView> RegistrarAndamento(
        [Description("Id do projeto.")] Guid projetoId,
        [Description("O que aconteceu (texto simples; cada linha vira um parágrafo).")] string texto,
        [Description("Tipo: VisitaTecnica, Obra, AcaoComunidade ou EntregaFinal (vazio: sem tipo).")] ProjectUpdateKind? tipo = null,
        [Description("Dia em que aconteceu (AAAA-MM-DD; vazio: hoje; não pode ser depois de hoje).")] DateOnly? dia = null,
        [Description("Horas que a pessoa dedicou nesse dia.")] decimal? horas = null) => McpRun.Do(async () =>
    {
        _access.RequireWrite();
        // Linhas em branco (separando paragrafos) nao viram paragrafos vazios.
        var lines = texto.Replace("\r\n", "\n").Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        if (lines.Count == 0) throw new AppException("Escreva o registro de andamento.");
        var request = new CreateProjectUpdateRequest
        {
            Text = RichText.FromPlainText(string.Join('\n', lines)),
            Kind = tipo,
            HappenedOn = dia,
            Hours = horas
        };
        return RegistroView.From(await _updates.CreateAsync(projetoId, request, _user.RequireId()));
    });

    [McpServerTool(Name = "lancar_horas", Title = "Lançar horas", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Lança horas de quem está conectado num projeto (precisa estar na equipe).")]
    public Task<LancamentoView> LancarHoras(
        [Description("Id do projeto.")] Guid projetoId,
        [Description("Horas (ex.: 2.5).")] decimal horas,
        [Description("Dia (AAAA-MM-DD; vazio: hoje).")] DateOnly? dia = null,
        [Description("O que fez (até 300 letras).")] string? oQueFez = null) => McpRun.Do(async () =>
    {
        _access.RequireWrite();
        var request = McpRun.Valid(new SaveHourEntryRequest { Date = dia ?? Mapping.Today, Hours = horas, Description = oQueFez });
        var entry = await _hours.CreateAsync(projetoId, request);
        return new LancamentoView(entry.Id, entry.VolunteerName, entry.Date, entry.Hours, entry.Description);
    });

    [McpServerTool(Name = "atualizar_valor_do_indicador", Title = "Atualizar indicador", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Atualiza o valor de um indicador do projeto (os ids vêm em ver_indicadores). Valor vazio volta a " +
                 "\"não informado\", que é diferente de zero.")]
    public Task<IndicadorView> AtualizarValorDoIndicador(
        [Description("Id do indicador.")] Guid indicadorId,
        [Description("Valor novo (vazio: não informado).")] decimal? valor) => McpRun.Do(async () =>
    {
        _access.RequireWrite();
        var current = await _db.Indicators.Where(i => i.Id == indicadorId)
                          .Select(i => new { i.Name, i.Unit, i.NationalIndicatorId })
                          .FirstOrDefaultAsync()
                      ?? throw AppException.NotFound("Indicador");
        var request = McpRun.Valid(new SaveIndicatorRequest
        {
            Name = current.Name,
            Unit = current.Unit,
            Value = valor,
            NationalIndicatorId = current.NationalIndicatorId
        });
        return IndicadorView.From(await _indicators.UpdateAsync(indicadorId, request));
    });
}
