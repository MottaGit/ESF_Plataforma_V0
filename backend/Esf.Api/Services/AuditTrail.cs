using System.Globalization;
using System.Text.Json;
using Esf.Api.Common;
using Esf.Api.Data;
using Esf.Api.Domain;
using Esf.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Esf.Api.Services;

/// <summary>Uma linha de "campo: antes -> depois" do historico.</summary>
public record AuditChange(string Field, string Before, string After);

/// <summary>
/// Registra no historico (AuditEntries) as alteracoes feitas por pessoas logadas, no mesmo SaveChanges da
/// alteracao. O que nao vem de uma pessoa (dados de demonstracao, rotinas internas) nao entra.
/// </summary>
public class AuditInterceptor : SaveChangesInterceptor
{
    // Quem age vem do proprio contexto: o login da requisicao ou, na fila em segundo plano, quem pediu a tarefa.
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is EsfDbContext { CurrentUserId: { } userId } db)
            await AuditTrail.RecordAsync(db, userId, cancellationToken);

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

public static class AuditTrail
{
    /// <summary>Referencia a um voluntario, resolvida para o nome atual na hora de exibir.</summary>
    public static string VolunteerRef(Guid? id) => id.HasValue ? $"[[vol:{id:N}]]" : "—";

    public static string ProgramRef(Guid? id) => id.HasValue ? $"[[prog:{id:N}]]" : "—";

    private const string Hidden = "(dado pessoal)";

    /// <summary>Campos acompanhados em cada tipo e o nome exibido. Fora desta lista, a mudanca nao entra.</summary>
    private static readonly Dictionary<Type, Dictionary<string, string>> Fields = new()
    {
        [typeof(Project)] = new()
        {
            ["Name"] = "Nome", ["Status"] = "Status", ["ProgramId"] = "Programa", ["OwnerVolunteerId"] = "Responsável",
            ["StartDate"] = "Início", ["EndDateForecast"] = "Previsão de término", ["ClosedOn"] = "Encerrado em",
            ["IsArchived"] = "Arquivado",
            ["Description"] = "Descrição", ["Objective"] = "Objetivo", ["Address"] = "Endereço",
            ["District"] = "Bairro", ["City"] = "Cidade", ["State"] = "Estado"
        },
        [typeof(Activity)] = new()
        {
            ["Title"] = "Título", ["Status"] = "Status", ["Priority"] = "Prioridade",
            ["AssignedVolunteerId"] = "Responsável", ["DueDate"] = "Prazo", ["BlockedReason"] = "O que está travando",
            ["Description"] = "Descrição", ["Kind"] = "Tipo", ["VisitShift"] = "Turno da visita",
            ["VisitTime"] = "Hora da visita", ["CompanionVolunteerId"] = "Acompanhante"
        },
        [typeof(Volunteer)] = new()
        {
            ["Name"] = "Nome", ["Email"] = "E-mail", ["Phone"] = "Telefone", ["Sector"] = "Setor",
            ["Skills"] = "Competências", ["Notes"] = "Observações", ["Status"] = "Situação",
            ["BirthDay"] = "Aniversário (dia)", ["BirthMonth"] = "Aniversário (mês)", ["PhotoStoredName"] = "Foto",
            ["HomeDistrict"] = "Bairro onde mora", ["HomeCity"] = "Cidade onde mora", ["Transport"] = "Deslocamento",
            ["AvailabilityMask"] = "Turnos livres"
        },
        [typeof(User)] = new()
        {
            ["Name"] = "Nome", ["Email"] = "E-mail", ["Role"] = "Perfil", ["IsActive"] = "Ativo",
            ["VolunteerId"] = "Voluntário vinculado", ["PasswordHash"] = "Senha", ["TermsVersion"] = "Política aceita (versão)"
        },
        [typeof(Indicator)] = new() { ["Name"] = "Nome", ["Value"] = "Valor", ["Unit"] = "Unidade" },
        [typeof(ProjectFile)] = new() { ["Description"] = "Legenda" },
        [typeof(ProjectUpdate)] = new() { ["Text"] = "Texto", ["Kind"] = "Tipo" },
        [typeof(ProjectProgram)] = new()
        {
            ["Name"] = "Nome", ["Status"] = "Situação", ["Icon"] = "Ícone", ["Color"] = "Cor",
            ["Description"] = "O que o programa faz", ["Objective"] = "Objetivo", ["Audience"] = "Para quem",
            ["PublicToken"] = "Link da página pública"
        },
        [typeof(ProgramTemplateActivity)] = new()
        {
            ["Title"] = "Título", ["Description"] = "Descrição", ["Priority"] = "Prioridade",
            ["DueDays"] = "Prazo (dias após o início)"
        },
        [typeof(ProgramTemplateIndicator)] = new() { ["Name"] = "Nome", ["Unit"] = "Unidade", ["Target"] = "Meta do programa" },
        [typeof(ProgramPartner)] = new()
        {
            ["Name"] = "Nome", ["Role"] = "Papel", ["ContactName"] = "Pessoa de contato", ["Email"] = "E-mail",
            ["Phone"] = "Telefone", ["Notes"] = "Observações"
        },
        [typeof(ActivityChecklistItem)] = new() { ["Text"] = "Item", ["Done"] = "Feito" },
        [typeof(ActivityComment)] = new() { ["Text"] = "Texto" },
        [typeof(ProjectVolunteer)] = new() { ["RoleInProject"] = "Função" },
        [typeof(SignedDocument)] = new() { ["SignedOn"] = "Assinado em" },
        [typeof(ProjectHourEntry)] = new()
        {
            ["VolunteerId"] = "Voluntário", ["Date"] = "Data", ["Hours"] = "Horas", ["Description"] = "O que fez"
        },
        [typeof(VolunteerStatusChange)] = new() { ["Status"] = "Status", ["StartsOn"] = "A partir de" },
        [typeof(Organization)] = new()
        {
            ["Name"] = "Nome", ["LegalName"] = "Razão social", ["Cnpj"] = "CNPJ", ["Email"] = "E-mail",
            ["Phone"] = "Telefone", ["Website"] = "Site", ["City"] = "Cidade", ["State"] = "Estado",
            ["SignatoryName"] = "Quem assina", ["SignatoryRole"] = "Cargo de quem assina",
            ["SignatoryNote"] = "Linha abaixo do cargo", ["LogoUrl"] = "Logo", ["SignatureStoredName"] = "Assinatura",
            ["DriveFolderName"] = "Pasta do Google Drive"
        },
        [typeof(AiAccessKey)] = new() { ["Name"] = "Nome", ["Scope"] = "Permissão", ["RevokedAt"] = "Revogada em" }
    };

    /// <summary>Campos cujo valor nunca vai para o historico (so o fato de terem mudado).</summary>
    private static readonly Dictionary<Type, HashSet<string>> MaskedFields = new()
    {
        [typeof(Volunteer)] = new()
        {
            "Name", "Email", "Phone", "Skills", "Notes", "BirthDay", "BirthMonth", "PhotoStoredName",
            "HomeDistrict", "HomeCity", "Transport", "AvailabilityMask"
        },
        [typeof(User)] = new() { "PasswordHash" },
        [typeof(Organization)] = new() { "LogoUrl", "SignatureStoredName" },
        // O codigo do link publico nao vai para o historico: so que a pagina foi ligada, desligada ou trocada.
        [typeof(ProjectProgram)] = new() { "PublicToken" },
        // Contato do parceiro e uma pessoa: so registra que mudou (nome e papel da organizacao aparecem).
        [typeof(ProgramPartner)] = new() { "ContactName", "Email", "Phone", "Notes" }
    };

    public static async Task RecordAsync(EsfDbContext db, Guid userId, CancellationToken cancellationToken)
    {
        db.ChangeTracker.DetectChanges();
        var entries = db.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e => Fields.ContainsKey(e.Entity.GetType()))
            .ToList();

        // A primeira linha do historico de status de um voluntario novo ja esta no "criou o voluntario".
        var newVolunteers = entries
            .Where(e => e.State == EntityState.Added && e.Entity is Volunteer)
            .Select(e => ((Volunteer)e.Entity).Id)
            .ToHashSet();
        entries.RemoveAll(e => e.Entity is VolunteerStatusChange c && newVolunteers.Contains(c.VolunteerId));
        if (entries.Count == 0) return;

        var userName = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Volunteer != null ? u.Volunteer.Name : u.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? "Alguém";

        foreach (var entry in entries)
        {
            var action = entry.State switch
            {
                EntityState.Added => AuditAction.Created,
                EntityState.Deleted => AuditAction.Deleted,
                _ => AuditAction.Updated
            };

            var changes = action == AuditAction.Updated ? Changes(entry) : new List<AuditChange>();
            // So o UpdatedAt (ou outro campo nao acompanhado) mudou: nao e uma alteracao de verdade.
            if (action == AuditAction.Updated && changes.Count == 0) continue;

            var (type, label, id, projectId) = Describe(entry.Entity);
            db.AuditEntries.Add(new AuditEntry
            {
                // Cada nucleo ve so o proprio historico; o da gestao nacional fica sem nucleo.
                OrganizationId = db.CurrentOrganizationId,
                At = DateTime.UtcNow,
                UserId = userId,
                UserName = Truncate(userName, 160),
                Action = action,
                EntityType = type,
                EntityId = id,
                EntityLabel = Truncate(label, 300),
                ProjectId = projectId,
                Changes = changes.Count > 0 ? JsonSerializer.Serialize(changes) : null,
                Via = db.CurrentVia is { } via ? Truncate(via, 80) : null
            });
        }
    }

    private static (string Type, string Label, Guid Id, Guid? ProjectId) Describe(object entity) => entity switch
    {
        Project p => ("Projeto", p.Name, p.Id, p.Id),
        Activity a => ("Tarefa", a.Title, a.Id, a.ProjectId),
        Volunteer v => ("Voluntário", VolunteerRef(v.Id), v.Id, null),
        User u => ("Usuário", u.Name, u.Id, null),
        Indicator i => ("Indicador", i.Name, i.Id, i.ProjectId),
        ProjectFile f => ("Arquivo", f.FileName, f.Id, f.ProjectId),
        ProjectUpdate u => ("Registro de andamento", Truncate(RichText.ToPlainText(u.Text), 80), u.Id, u.ProjectId),
        ProjectProgram g => ("Programa", g.Name, g.Id, null),
        ProjectVolunteer pv => ("Equipe", VolunteerRef(pv.VolunteerId), pv.VolunteerId, pv.ProjectId),
        ProjectHourEntry h => ("Horas",
            $"{VolunteerRef(h.VolunteerId)}: {TextHelpers.Hours(h.Hours)} h em {h.Date:dd/MM/yyyy}",
            h.Id, h.ProjectId),
        SignedDocument d => ("Documento assinado",
            d.Kind == SignedDocumentKind.VolunteerTerm
                ? $"Termo de adesão de {VolunteerRef(d.VolunteerId)}"
                : "Autorização de imagem dos beneficiários",
            d.Id, d.ProjectId),
        VolunteerStatusChange c => ("Histórico de status",
            $"{VolunteerRef(c.VolunteerId)}: {(c.Status.HasValue ? Format(typeof(VolunteerStatusChange), "Status", c.Status) : "sem registro")} a partir de {c.StartsOn:dd/MM/yyyy}",
            c.Id, null),
        ProgramTemplateActivity a => ("Modelo do programa", $"{a.Program?.Name ?? "Programa"}: tarefa \"{a.Title}\"", a.Id, null),
        ProgramTemplateIndicator i => ("Modelo do programa", $"{i.Program?.Name ?? "Programa"}: indicador \"{i.Name}\"", i.Id, null),
        ProgramPartner p => ("Parceiro do programa", $"{p.Program?.Name ?? "Programa"}: {p.Name}", p.Id, null),
        ActivityChecklistItem c => ("Checklist", $"{c.Activity?.Title ?? "Tarefa"}: {c.Text}", c.Id, c.Activity?.ProjectId),
        ActivityComment c => ("Comentário", $"{c.Activity?.Title ?? "Tarefa"}: {Truncate(c.Text, 80)}", c.Id, c.Activity?.ProjectId),
        Organization o => ("Organização", o.Name, o.Id, null),
        AiAccessKey k => ("Chave de IA",
            k.Kind == AiKeyKind.OAuth ? $"{k.Name} (conectada pelo login)" : $"{k.Name} ({k.Prefix}…)", k.Id, null),
        _ => ("Registro", entity.GetType().Name, Guid.Empty, null)
    };

    private static List<AuditChange> Changes(EntityEntry entry)
    {
        var type = entry.Entity.GetType();
        var labels = Fields[type];
        var masked = MaskedFields.GetValueOrDefault(type) ?? new HashSet<string>();
        var changes = new List<AuditChange>();

        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (!property.IsModified || !labels.TryGetValue(name, out var label)) continue;
            if (Equals(property.OriginalValue, property.CurrentValue)) continue;

            if (masked.Contains(name))
            {
                changes.Add(new AuditChange(label, Hidden, Hidden));
                continue;
            }

            changes.Add(new AuditChange(label, Format(type, name, property.OriginalValue),
                Format(type, name, property.CurrentValue)));
        }

        return changes;
    }

    private static string Format(Type type, string property, object? value)
    {
        if (value is null) return "—";
        if (value is Guid id)
            return property.EndsWith("VolunteerId", StringComparison.Ordinal)
                ? VolunteerRef(id)
                : property == "ProgramId" ? ProgramRef(id) : id.ToString();

        return value switch
        {
            string text when type == typeof(ProjectUpdate) => Truncate(RichText.ToPlainText(text), 160),
            string key when type == typeof(ProjectProgram) && property == "Icon" =>
                ProgramAppearance.Icons.GetValueOrDefault(key, key),
            string key when type == typeof(ProjectProgram) && property == "Color" =>
                ProgramAppearance.Colors.GetValueOrDefault(key, key),
            string text => Truncate(text, 160),
            bool flag => flag ? "sim" : "não",
            decimal number => Math.Round(number, 2).ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ','),
            DateOnly date => date.ToString("dd/MM/yyyy"),
            DateTime moment => TextHelpers.BrasiliaTime(moment).ToString("dd/MM/yyyy HH:mm"),
            ProjectUpdateKind kind => UpdateKinds.Label(kind),
            ProjectStatus status => status switch
            {
                ProjectStatus.Planejamento => "Planejamento",
                ProjectStatus.EmAndamento => "Em andamento",
                ProjectStatus.Pausado => "Pausado",
                ProjectStatus.Concluido => "Concluído",
                _ => "Cancelado"
            },
            ActivityStatus status => status switch
            {
                ActivityStatus.AFazer => "Não iniciada",
                ActivityStatus.EmAndamento => "Em andamento",
                ActivityStatus.Bloqueada => "Bloqueada",
                _ => "Concluída"
            },
            ActivityPriority priority => priority switch
            {
                ActivityPriority.Baixa => "Baixa",
                ActivityPriority.Media => "Média",
                _ => "Alta"
            },
            VolunteerStatus status => status switch
            {
                VolunteerStatus.Ativo => "Ativo",
                VolunteerStatus.Inativo => "Inativo",
                VolunteerStatus.ExMembro => "Ex-membro",
                _ => "Afastado"
            },
            UserRole role => role switch
            {
                UserRole.Administrador => "Administrador",
                UserRole.Coordenador => "Coordenador",
                _ => "Usuário"
            },
            ProgramStatus status => status == ProgramStatus.Ativo ? "Ativo" : "Arquivado",
            ActivityKind kind => kind == ActivityKind.Visita ? "Visita" : "Tarefa",
            AiKeyScope scope => scope == AiKeyScope.LeituraEscrita ? "Consultar e gravar" : "Só consultar",
            Shift shift => shift switch { Shift.Manha => "Manhã", Shift.Tarde => "Tarde", _ => "Noite" },
            VolunteerSector sector => sector switch
            {
                VolunteerSector.Juridico => "Jurídico",
                VolunteerSector.Comunicacao => "Comunicação",
                _ => sector.ToString()
            },
            _ => Truncate(value.ToString() ?? "—", 160)
        };
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";
}
