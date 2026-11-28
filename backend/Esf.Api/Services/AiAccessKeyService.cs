using Esf.Api.Common;
using Esf.Api.Data;
using Esf.Api.Domain;
using Esf.Api.Domain.Entities;
using Esf.Api.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Esf.Api.Services;

/// <summary>
/// Chaves de acesso para IA (Configuracoes › Conectar uma IA). Cada pessoa cria, ve e revoga as proprias; o
/// administrador ve as do nucleo e revoga qualquer uma. A conta so da gestao nacional (sem nucleo) nao cria.
/// </summary>
public class AiAccessKeyService
{
    private readonly EsfDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly McpOptions _options;

    public AiAccessKeyService(EsfDbContext db, ICurrentUser currentUser, IOptions<McpOptions> options)
    {
        _db = db;
        _currentUser = currentUser;
        _options = options.Value;
    }

    public int KeyLifetimeDays => Math.Max(1, _options.KeyLifetimeDays);

    /// <summary>As chaves de quem esta logado, as mais novas primeiro.</summary>
    public Task<List<AiKeyDto>> ListMineAsync()
    {
        var me = _currentUser.RequireId();
        return ListAsync(_db.AiAccessKeys.Where(k => k.UserId == me));
    }

    /// <summary>Todas as chaves do nucleo (administrador).</summary>
    public Task<List<AiKeyDto>> ListNucleoAsync() => ListAsync(_db.AiAccessKeys);

    public async Task<CreatedAiKeyDto> CreateAsync(CreateAiKeyRequest request)
    {
        EnsureEnabled();
        var me = _currentUser.RequireId();
        if (_currentUser.OrganizationId is null)
            throw new AppException("Conectar uma IA vale só para quem é de um núcleo.");

        var now = DateTime.UtcNow;
        var active = await _db.AiAccessKeys.CountAsync(k =>
            k.UserId == me && k.Kind == AiKeyKind.Chave && k.RevokedAt == null && k.ExpiresAt > now);
        if (active >= McpOptions.MaxActiveKeysPerUser)
            throw new AppException($"Você já tem {McpOptions.MaxActiveKeysPerUser} chaves valendo. Revogue alguma antes de criar outra.");

        var token = AiKeyAuthentication.NewToken();
        var key = new AiAccessKey
        {
            UserId = me,
            Name = request.Name.Trim(),
            Prefix = AiKeyAuthentication.PrefixOf(token),
            TokenHash = AiKeyAuthentication.Hash(token),
            Scope = request.Scope!.Value,
            CreatedAt = now,
            ExpiresAt = now.AddDays(KeyLifetimeDays)
        };
        _db.AiAccessKeys.Add(key);
        await _db.SaveChangesAsync();

        var dto = (await ListAsync(_db.AiAccessKeys.Where(k => k.Id == key.Id))).Single();
        return new CreatedAiKeyDto(dto, token);
    }

    /// <summary>A IA para de entrar com esta chave no proximo pedido. Da propria pessoa, ou qualquer uma do nucleo (administrador).</summary>
    public async Task RevokeAsync(Guid id)
    {
        var me = _currentUser.RequireId();
        var key = await _db.AiAccessKeys.FirstOrDefaultAsync(k => k.Id == id) ?? throw AppException.NotFound("Chave", feminine: true);
        if (key.UserId != me && !_currentUser.IsAdmin)
            throw AppException.Forbidden("Só quem criou a chave ou um administrador pode revogá-la.");
        if (key.RevokedAt is not null) return;

        key.RevokedAt = DateTime.UtcNow;
        key.RevokedByUserId = me;
        await _db.SaveChangesAsync();
    }

    /// <summary>Acesso desativado: as chaves dele deixam de valer de vez (reativar nao as traz de volta).</summary>
    public static async Task RevokeAllOfUserAsync(EsfDbContext db, Guid userId, Guid? revokedBy)
    {
        var now = DateTime.UtcNow;
        var keys = await db.AiAccessKeys.Where(k => k.UserId == userId && k.RevokedAt == null).ToListAsync();
        foreach (var key in keys)
        {
            key.RevokedAt = now;
            key.RevokedByUserId = revokedBy;
        }
    }

    private void EnsureEnabled()
    {
        if (!_options.Enabled)
            throw new AppException("A conexão com IA está desligada neste servidor.");
    }

    private async Task<List<AiKeyDto>> ListAsync(IQueryable<AiAccessKey> query)
    {
        var now = DateTime.UtcNow;
        return await query
            .OrderByDescending(k => k.CreatedAt)
            .Select(k => new AiKeyDto(k.Id, k.Name, k.Prefix, k.Scope, k.Kind, k.CreatedAt, k.ExpiresAt, k.LastUsedAt, k.RevokedAt,
                k.RevokedAt == null && k.ExpiresAt > now, k.UserId,
                k.User!.Volunteer != null ? k.User.Volunteer.Name : k.User.Name))
            .ToListAsync();
    }
}
