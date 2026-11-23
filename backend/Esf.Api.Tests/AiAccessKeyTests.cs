using System.Security.Claims;
using Esf.Api.Common;
using Esf.Api.Domain;
using Esf.Api.Domain.Entities;
using Esf.Api.Dtos;
using Esf.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Esf.Api.Tests;

/// <summary>
/// Chave de acesso para IA (servidor MCP): o codigo so aparece na criacao, a IA entra como a dona da chave com o perfil
/// e o nucleo lidos do banco a cada pedido, e revogar, vencer ou desativar o acesso corta na hora.
/// </summary>
public class AiAccessKeyTests
{
    private static AiAccessKeyService Service(Data.EsfDbContext db, ICurrentUser user, McpOptions? options = null) =>
        new(db, user, Options.Create(options ?? new McpOptions()));

    private static CreateAiKeyRequest Request(AiKeyScope scope = AiKeyScope.LeituraEscrita) =>
        new() { Name = "Claude do notebook", Scope = scope };

    /// <summary>Acesso de perfil Usuario no nucleo, ligado ao voluntario "Sem acesso" (ou a nenhum).</summary>
    private static async Task<TestUser> MemberAsync(TwoNucleos f, Nucleo nucleo, bool withVolunteer = true)
    {
        await using var db = f.SystemContext();
        var user = new User
        {
            OrganizationId = nucleo.OrganizationId, Name = "Membro", Email = $"membro.{Guid.NewGuid():N}@teste.org",
            Role = UserRole.Usuario, VolunteerId = withVolunteer ? nucleo.VolunteerWithoutAccessId : null
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return new TestUser { Id = user.Id, Name = user.Name, Role = UserRole.Usuario, OrganizationId = nucleo.OrganizationId };
    }

    private static async Task<ClaimsPrincipal?> ValidateAsync(TwoNucleos f, string token, DateTime? now = null)
    {
        // Como no pedido ao /mcp: ainda sem ninguem logado.
        await using var db = f.Context(TestUser.Anonymous);
        return await AiKeyAuthentication.ValidateAsync(db, token, now ?? DateTime.UtcNow);
    }

    [Fact]
    public async Task KeyLogsInAsItsOwnerWithTheNucleoAndProfileFromTheDatabase()
    {
        var f = await TwoNucleos.CreateAsync();

        CreatedAiKeyDto created;
        await using (var db = f.Context(f.A.Admin))
            created = await Service(db, f.A.Admin).CreateAsync(Request());

        Assert.StartsWith(AiKeyAuthentication.TokenPrefix, created.Token);
        Assert.StartsWith(created.Key.Prefix, created.Token);
        Assert.True(created.Key.IsActive);
        Assert.Equal("Voluntario a", created.Key.UserName);

        // So o hash fica no banco.
        await using (var db = f.SystemContext())
            Assert.DoesNotContain(await db.AiAccessKeys.Select(k => k.TokenHash).ToListAsync(), h => h == created.Token);

        var principal = await ValidateAsync(f, created.Token);
        Assert.NotNull(principal);
        Assert.Equal(f.A.AdminUserId.ToString(), principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(f.A.OrganizationId.ToString(), principal.FindFirstValue(CurrentUser.OrganizationClaim));
        Assert.Equal(nameof(UserRole.Administrador), principal.FindFirstValue(ClaimTypes.Role));
        Assert.Equal("Claude do notebook", principal.FindFirstValue(AiKeyAuthentication.KeyNameClaim));
        Assert.Equal(nameof(AiKeyScope.LeituraEscrita), principal.FindFirstValue(AiKeyAuthentication.ScopeClaim));

        // Perfil mudou depois da chave: vale o novo, no proximo pedido.
        await using (var db = f.SystemContext())
        {
            var admin = await db.Users.FirstAsync(u => u.Id == f.A.AdminUserId);
            admin.Role = UserRole.Usuario;
            await db.SaveChangesAsync();
        }
        Assert.Equal(nameof(UserRole.Usuario), (await ValidateAsync(f, created.Token))!.FindFirstValue(ClaimTypes.Role));

        await using (var db = f.SystemContext())
            Assert.NotNull((await db.AiAccessKeys.FirstAsync(k => k.Id == created.Key.Id)).LastUsedAt);
    }

    [Fact]
    public async Task UnknownRevokedOrExpiredKeysAreRefused()
    {
        var f = await TwoNucleos.CreateAsync();
        await using var db = f.Context(f.A.Admin);
        var service = Service(db, f.A.Admin);
        var created = await service.CreateAsync(Request());

        Assert.Null(await ValidateAsync(f, "esf_nao-existe"));
        Assert.Null(await ValidateAsync(f, "um-jwt-qualquer"));
        // Vence depois da validade.
        Assert.Null(await ValidateAsync(f, created.Token, DateTime.UtcNow.AddDays(new McpOptions().KeyLifetimeDays + 1)));

        await service.RevokeAsync(created.Key.Id);
        Assert.Null(await ValidateAsync(f, created.Token));
        Assert.False(Assert.Single(await service.ListMineAsync(), k => k.Id == created.Key.Id).IsActive);
    }

    [Fact]
    public async Task DeactivatingTheAccessRevokesItsKeys()
    {
        var f = await TwoNucleos.CreateAsync();
        var member = await MemberAsync(f, f.A);

        string token;
        await using (var db = f.Context(member))
            token = (await Service(db, member).CreateAsync(Request())).Token;
        Assert.NotNull(await ValidateAsync(f, token));

        await using (var db = f.Context(f.A.Admin))
            await new UserService(db).UpdateAsync(member.Id!.Value,
                new UpdateUserRequest { Role = UserRole.Usuario, IsActive = false }, f.A.AdminUserId);
        Assert.Null(await ValidateAsync(f, token));

        // Reativar nao traz a chave de volta.
        await using (var db = f.Context(f.A.Admin))
            await new UserService(db).UpdateAsync(member.Id!.Value,
                new UpdateUserRequest { Role = UserRole.Usuario, IsActive = true }, f.A.AdminUserId);
        Assert.Null(await ValidateAsync(f, token));
    }

    [Fact]
    public async Task OnlyTheOwnerOrAnAdminRevokesAndTheAdminSeesTheNucleoKeys()
    {
        var f = await TwoNucleos.CreateAsync();
        var member = await MemberAsync(f, f.A);
        var other = await MemberAsync(f, f.A, withVolunteer: false);

        Guid memberKey;
        await using (var db = f.AuditedContext(member))
            memberKey = (await Service(db, member).CreateAsync(Request(AiKeyScope.Leitura))).Key.Id;

        await using (var db = f.Context(other))
        {
            var error = await Assert.ThrowsAsync<AppException>(() => Service(db, other).RevokeAsync(memberKey));
            Assert.Equal(403, error.StatusCode);
            Assert.Empty(await Service(db, other).ListMineAsync());
        }

        // Administrador de outro nucleo nem acha a chave.
        await using (var db = f.Context(f.B.Admin))
        {
            var error = await Assert.ThrowsAsync<AppException>(() => Service(db, f.B.Admin).RevokeAsync(memberKey));
            Assert.Equal(404, error.StatusCode);
            Assert.DoesNotContain(await Service(db, f.B.Admin).ListNucleoAsync(), k => k.Id == memberKey);
        }

        await using (var db = f.AuditedContext(f.A.Admin))
        {
            var service = Service(db, f.A.Admin);
            Assert.Contains(await service.ListNucleoAsync(), k => k.Id == memberKey && k.UserName == "Sem acesso a");
            await service.RevokeAsync(memberKey);
        }

        // Criar e revogar ficam no historico.
        await using (var db = f.Context(f.A.Admin))
        {
            var entries = await db.AuditEntries.Where(e => e.EntityType == "Chave de IA").ToListAsync();
            Assert.Contains(entries, e => e.Action == AuditAction.Created && e.UserId == member.Id);
            Assert.Contains(entries, e => e.Action == AuditAction.Updated && e.UserId == f.A.AdminUserId);
        }
    }

    [Fact]
    public async Task NationalOnlyAccountsAndDisabledServersDoNotCreateKeys()
    {
        var f = await TwoNucleos.CreateAsync();
        var national = new TestUser { Id = Guid.NewGuid(), Name = "Nacional", IsNational = true };
        await using (var db = f.Context(national))
            await Assert.ThrowsAsync<AppException>(() => Service(db, national).CreateAsync(Request()));

        await using (var db = f.Context(f.A.Admin))
            await Assert.ThrowsAsync<AppException>(() =>
                Service(db, f.A.Admin, new McpOptions { Enabled = false }).CreateAsync(Request()));
    }
}
