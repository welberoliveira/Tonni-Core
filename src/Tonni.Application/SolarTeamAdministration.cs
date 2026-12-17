using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarTeamAddress(string? PostalCode = null, string? Street = null, string? Number = null,
    string? Complement = null, string? Neighborhood = null, string? City = null, string? State = null);

public sealed record SolarTeamProfile(string? JobTitle = null, string? Cpf = null, DateOnly? BirthDate = null,
    string? Phone = null, string? Mobile = null, string? About = null, bool Engineer = false, string? Crea = null,
    string? CreaState = null, SolarTeamAddress? Address = null, bool RemoveCpf = false);

public sealed record SolarTeamMember(TeamMember Member, SolarTeamProfile Profile, string? CpfEnding, bool HasAvatar);
public sealed record SolarTeamPhoto(string? Name, string? Content);
public sealed record SolarTeamCreate(TeamInviteInput? Invite, SolarTeamProfile? Profile, bool Active = true, SolarTeamPhoto? Photo = null);
public sealed record SolarTeamChange(string? Name, TeamChange? Access, SolarTeamProfile? Profile, bool RemovePhoto = false, SolarTeamPhoto? Photo = null);

public sealed partial class TeamAdministration
{
    public const string SolarTeamPath = "/equipe/usuarios";
    public const int SolarPhotoLimit = 1024 * 1024;
    public static IReadOnlyList<string> SolarStates { get; } = Array.AsReadOnly("AC AL AP AM BA CE DF ES GO MA MT MS MG PA PB PR PE PI RJ RN RS RO RR SC SP SE TO".Split(' '));

    private sealed record SolarTeamPrepared(SolarTeamProfile Profile, bool Active, byte[]? Avatar);

    public static Membership AcceptedMembership(Invitation invite, Guid branch, Guid account, string[] permissions) => new()
    {
        AccountId = account, CompanyId = invite.CompanyId, BranchId = branch,
        Role = invite.ThirdPartyId.HasValue ? Roles.Technician : invite.Role,
        Permissions = invite.ThirdPartyId.HasValue ? [] : permissions, ThirdPartyId = invite.ThirdPartyId,
        Active = invite.SolarTeamStartsActive != false, SolarTeamName = invite.SolarTeamStartsActive.HasValue ? invite.InvitedName : null,
        SolarTeamOrigin = invite.SolarTeamStartsActive.HasValue ? invite.Id : null,
        SolarTeamProfile = invite.SolarTeamProfile, SolarTeamAvatar = invite.SolarTeamAvatar
    };

    public async Task<Guid> InviteSolarAsync(SolarTeamCreate form, string inviteUrl, Upload? upload, FileVerification verifier, CancellationToken ct)
    {
        RequireSolarTeam();
        var input = form.Invite ?? throw new InvalidData("Confira os dados de acesso do convite.");
        var name = CompanyService.Text(input.Name, "Nome completo", 150);
        if (input.Operation is null) throw new InvalidData("Identifique o envio do convite.");
        if (form.Profile?.RemoveCpf == true) throw new InvalidData("O convite ainda não tem CPF cadastrado.");
        var values = NormalizeSolarProfile(form.Profile ?? new());
        var avatar = await ReadSolarPhotoAsync(upload, form.Photo, verifier, ct);
        return await InviteAsync(input with { Name = name }, inviteUrl, new(values, form.Active, avatar), ct);
    }

    public async Task<SolarTeamMember> SolarMemberAsync(Guid id, CancellationToken ct)
    {
        RequireSolarTeam();
        var member = await MemberAsync(id, ct);
        var row = await SolarMembership(id, member.Branch).AsNoTracking()
            .Select(row => new { row.SolarTeamOrigin, row.SolarTeamProfile, HasAvatar = row.SolarTeamAvatar != null })
            .SingleAsync(ct);
        var profile = ReadSolarProfile(access.CompanyId, row.SolarTeamOrigin ?? id, row.SolarTeamProfile);
        audit.Log(id, "solar.equipe.ficha_consultar", branch: member.Branch);
        await SaveAsync(ct);
        return new(member, profile with { Cpf = null }, profile.Cpf?[^4..], row.HasAvatar);
    }

    public async Task<byte[]> SolarAvatarAsync(Guid id, CancellationToken ct)
    {
        RequireSolarTeam();
        var member = await MemberAsync(id, ct);
        var row = await SolarMembership(id, member.Branch).AsNoTracking()
            .Select(row => new { row.SolarTeamOrigin, row.SolarTeamAvatar }).SingleAsync(ct);
        var avatar = OpenSolarAvatar(access.CompanyId, row.SolarTeamOrigin ?? id, row.SolarTeamAvatar) ?? throw new MissingRecord();
        audit.Log(id, "solar.equipe.foto_consultar", branch: member.Branch);
        await SaveAsync(ct);
        return avatar;
    }

    public async Task UpdateSolarMemberAsync(Guid id, SolarTeamChange form, Upload? upload, FileVerification verifier, CancellationToken ct)
    {
        RequireSolarTeam();
        var name = CompanyService.Text(form.Name, "Nome completo", 150);
        var values = NormalizeSolarProfile(form.Profile ?? new());
        var change = form.Access ?? throw new InvalidData("Confira o perfil e a situação do acesso.");
        if (form.RemovePhoto && (upload is not null || form.Photo is not null))
            throw new InvalidData("Escolha entre substituir e remover a foto.");
        var avatar = await ReadSolarPhotoAsync(upload, form.Photo, verifier, ct);
        await UpdateMemberAsync(id, change, false, row =>
        {
            var origin = row.SolarTeamOrigin ?? row.Id;
            var cpf = values.Cpf;
            if (cpf is null && form.Profile?.RemoveCpf != true)
                cpf = ReadSolarProfile(row.CompanyId, origin, row.SolarTeamProfile).Cpf;
            row.SolarTeamOrigin = origin;
            row.SolarTeamName = name;
            row.SolarTeamProfile = SealSolarProfile(row.CompanyId, origin, values with { Cpf = cpf });
            if (form.RemovePhoto || avatar is not null)
                row.SolarTeamAvatar = avatar is null ? null : SolarProtector(row.CompanyId, origin, "foto").Protect(avatar);
            audit.Log(id, "solar.equipe.ficha_editar", branch: row.BranchId);
        }, ct);
    }

    private IQueryable<Membership> SolarMembership(Guid id, Guid branch) =>
        db.Memberships.Where(row => row.CompanyId == access.CompanyId && row.BranchId == branch && row.Id == id);

    private void RequireSolarTeam()
    {
        if (!HasSolarTeam) throw new MissingRecord();
        if (access.Support) throw new AccessDenied();
        access.RequireAdmin();
    }

    private void SetSolarInvite(Invitation invite, SolarTeamPrepared data)
    {
        invite.SolarTeamStartsActive = data.Active;
        invite.SolarTeamProfile = SealSolarProfile(invite.CompanyId, invite.Id, data.Profile);
        invite.SolarTeamAvatar = data.Avatar is null ? null : SolarProtector(invite.CompanyId, invite.Id, "foto").Protect(data.Avatar);
    }

    private bool SameSolarInvite(Invitation invite, SolarTeamPrepared? data)
    {
        if (data is null) return invite.SolarTeamStartsActive is null;
        if (invite.SolarTeamStartsActive != data.Active || ReadSolarProfile(invite.CompanyId, invite.Id, invite.SolarTeamProfile) != data.Profile)
            return false;
        var actual = OpenSolarAvatar(invite.CompanyId, invite.Id, invite.SolarTeamAvatar);
        return actual is null ? data.Avatar is null : data.Avatar is not null && actual.AsSpan().SequenceEqual(data.Avatar);
    }

    private IDataProtector SolarProtector(Guid company, Guid id, string use) => SolarProtector(protection, company, id, use);

    private static IDataProtector SolarProtector(IDataProtectionProvider provider, Guid company, Guid id, string use) =>
        provider.CreateProtector("Tonni.Solar.Equipe.v1", company.ToString("N"), id.ToString("N"), use);

    private string SealSolarProfile(Guid company, Guid origin, SolarTeamProfile profile) =>
        SolarProtector(company, origin, "perfil").Protect(JsonSerializer.Serialize(profile));

    private SolarTeamProfile ReadSolarProfile(Guid company, Guid origin, string? payload) => ReadSolarProfile(protection, company, origin, payload);

    internal static SolarTeamProfile ReadSolarProfile(IDataProtectionProvider provider, Guid company, Guid origin, string? payload)
    {
        if (payload is null) return new();
        try { return JsonSerializer.Deserialize<SolarTeamProfile>(SolarProtector(provider, company, origin, "perfil").Unprotect(payload)) ?? new(); }
        catch (Exception error) when (error is CryptographicException or JsonException)
        { throw new ExternalUnavailable("A ficha protegida está indisponível. Confira o chaveiro de Energia Solar."); }
    }

    private byte[]? OpenSolarAvatar(Guid company, Guid origin, byte[]? payload)
    {
        if (payload is null) return null;
        try { return SolarProtector(company, origin, "foto").Unprotect(payload); }
        catch (CryptographicException) { throw new ExternalUnavailable("A foto protegida está indisponível. Confira o chaveiro."); }
    }

    private static SolarTeamProfile NormalizeSolarProfile(SolarTeamProfile input)
    {
        var cpf = Optional(input.Cpf, "CPF", 14);
        if (cpf is not null)
        {
            if (input.RemoveCpf) throw new InvalidData("Escolha entre substituir ou remover o CPF.");
            cpf = CompanyService.TaxId(cpf);
            if (cpf is not { Length: 11 } || !cpf.All(char.IsAsciiDigit) || cpf.All(ch => ch == cpf[0]) || !SstEsocialEvents.ValidCpf(cpf))
                throw new InvalidData("Informe um CPF válido com 11 dígitos.");
        }
        if (input.BirthDate > SolarPlanPortal.Today(DateTimeOffset.UtcNow))
            throw new InvalidData("Confira a data de nascimento.");
        var crea = input.Engineer ? CompanyService.Text(input.Crea, "Número do CREA", 28) : null;
        var creaState = input.Engineer ? SolarState(CompanyService.Text(input.CreaState, "UF do CREA", 2)) : null;
        if (crea is not null && (!crea.Any(char.IsAsciiDigit) || crea.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('.' or '/' or '-'))))
            throw new InvalidData("Confira o número do CREA.");
        return new(Optional(input.JobTitle, "Cargo ou função", 90), cpf, input.BirthDate, SolarPhone(input.Phone, "Telefone"),
            SolarPhone(input.Mobile, "Celular ou WhatsApp"), Optional(input.About, "Sobre", 1200), input.Engineer, crea, creaState,
            SolarAddress(input.Address));
    }

    private static string? SolarPhone(string? input, string label)
    {
        var text = Optional(input, label, 31);
        if (text is null) return null;
        if (text.Skip(text.StartsWith('+') ? 1 : 0).Any(ch => !char.IsAsciiDigit(ch) && ch is not (' ' or '-' or '(' or ')' or '.')))
            throw new InvalidData($"Confira {label.ToLowerInvariant()} e informe o DDD.");
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length is < 10 or > 15) throw new InvalidData($"Confira {label.ToLowerInvariant()} e informe o DDD.");
        return (text.StartsWith('+') ? "+" : "") + digits;
    }

    private static string? SolarState(string? raw)
    {
        var state = Optional(raw, "UF", 2)?.ToUpperInvariant();
        if (state is not null && !SolarStates.Contains(state)) throw new InvalidData("Selecione uma UF válida.");
        return state;
    }

    private static SolarTeamAddress? SolarAddress(SolarTeamAddress? input)
    {
        if (input is null) return null;
        var zip = Optional(input.PostalCode, "CEP", 9);
        if (zip is not null)
        {
            zip = zip.Replace("-", "", StringComparison.Ordinal);
            if (zip.Length != 8 || zip.Any(ch => !char.IsAsciiDigit(ch))) throw new InvalidData("Informe o CEP com oito dígitos.");
        }
        var clean = new SolarTeamAddress(zip, Optional(input.Street, "Logradouro", 130), Optional(input.Number, "Número", 18),
            Optional(input.Complement, "Complemento", 80), Optional(input.Neighborhood, "Bairro", 100), Optional(input.City, "Cidade", 100),
            SolarState(input.State));
        return clean == new SolarTeamAddress() ? null : clean;
    }

    private static async Task<byte[]?> ReadSolarPhotoAsync(Upload? upload, SolarTeamPhoto? encoded, FileVerification verifier, CancellationToken ct)
    {
        if (upload is null && encoded is null) return null;
        if (upload is not null && encoded is not null) throw new InvalidData("Envie somente uma foto.");
        if (upload is not null && (upload.Length is <= 0 or > SolarPhotoLimit) ||
            encoded is not null && (encoded.Content is not { Length: > 0 } || encoded.Content.Length > (SolarPhotoLimit + 2) / 3 * 4))
            throw new InvalidData("Envie uma foto PNG ou JPEG de até 1 MB.");
        byte[] bytes;
        try
        {
            if (upload is not null)
            {
                bytes = new byte[(int)upload.Length];
                await upload.Content.ReadExactlyAsync(bytes, ct);
                if (await upload.Content.ReadAsync(new byte[1], ct) != 0) throw new InvalidData("Confira o tamanho da foto.");
            }
            else bytes = Convert.FromBase64String(encoded!.Content!);
        }
        catch (Exception error) when (error is FormatException or EndOfStreamException)
        { throw new InvalidData("O arquivo da foto está incompleto ou inválido."); }
        var name = Optional(upload?.Name ?? encoded?.Name, "Nome da foto", 160);
        if (bytes.Length is <= 0 or > SolarPhotoLimit || name is null || FileVerification.MediaType(name, bytes) is not ("image/png" or "image/jpeg")
            || !await verifier.CleanAsync(bytes, ct))
            throw new InvalidData("Envie uma foto PNG ou JPEG válida de até 1 MB.");
        return (ReportImage.Normalize(bytes, 420) ?? throw new InvalidData("A foto é inválida ou supera o limite de 16 megapixels.")).Jpeg;
    }
}
