using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityTechnician
{
    public Guid Id { get; init; }
    public Guid Branch { get; init; }
    public string Unit { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Login { get; init; }
    public string? Mobile { get; init; }
    [JsonIgnore] public string? CpfEnding { get; init; }
    public bool Active { get; init; }
    public int Version { get; init; }
    public string? Cpf => CpfEnding is { Length: 4 } value ? $"***.***.*{value[..2]}-{value[2..]}" : null;
}

public sealed record SecurityTechnicianChange(int Version, string? Mobile = null, string? Cpf = null, bool ClearCpf = false);

public sealed partial class TeamAdministration
{
    public bool HasSecurityTechnicians => product.Slug == "seguranca";

    public async Task<IReadOnlyList<SecurityTechnician>> SecurityTechniciansAsync(Guid? branch, string? search, bool? active,
        int offset, int count, CancellationToken ct)
    {
        RequireSecurityTechnicians();
        var units = FilterUnits(branch);
        var query = SecurityTechnicianRows(units);
        var term = CompanyService.Text(search, "Nome ou login", 150, false);
        if (term.Length > 0) query = query.Where(row => row.Name.Contains(term) || (row.Login != null && row.Login.Contains(term)));
        if (active.HasValue) query = query.Where(row => row.Active == active.Value);
        var rows = await query.OrderBy(row => row.Name).ThenBy(row => row.Unit).ThenBy(row => row.Id)
            .Skip(Math.Max(0, offset)).Take(Math.Clamp(count, 1, 100)).ToListAsync(ct);
        audit.Log(branch ?? access.CompanyId, "seguranca.tecnico_listar", branch: branch ?? access.BranchId);
        await SaveAsync(ct);
        return rows;
    }

    public async Task<SecurityTechnician> SecurityTechnicianAsync(Guid id, CancellationToken ct)
    {
        RequireSecurityTechnicians();
        var row = await FindSecurityTechnicianAsync(id, ct);
        audit.Log(id, "seguranca.tecnico_consultar", branch: row.Branch);
        await SaveAsync(ct);
        return row;
    }

    public async Task UpdateSecurityTechnicianAsync(Guid id, SecurityTechnicianChange input, CancellationToken ct)
    {
        RequireSecurityTechnicians();
        var target = await FindSecurityTechnicianAsync(id, ct);
        var cpf = NormalizeTechnicianCpf(input.Cpf);
        if (cpf is not null && input.ClearCpf) throw new InvalidData("Escolha informar um CPF ou remover o cadastrado.");
        var mobile = NormalizeTechnicianMobile(input.Mobile);
        await LockAsync([target.Branch], ct);
        var row = await db.Memberships.SingleOrDefaultAsync(member => member.CompanyId == access.CompanyId && member.BranchId == target.Branch &&
            member.Id == id && member.Role == Roles.Technician, ct) ?? throw new MissingRecord();
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (mobile == row.SecurityTechnicianMobile && cpf is null && (!input.ClearCpf || row.SecurityTechnicianCpfProtected is null)) return;

        row.SecurityTechnicianMobile = mobile;
        if (cpf is not null || input.ClearCpf)
        {
            row.SecurityTechnicianCpfProtected = cpf is null ? null : protection.CreateProtector("Tonni.Seguranca.Tecnico.Cpf.v1",
                row.CompanyId.ToString("D"), row.BranchId.ToString("D"), row.Id.ToString("D")).Protect(cpf);
            row.SecurityTechnicianCpfEnding = cpf?[^4..];
        }
        row.Version++;
        audit.Log(id, "seguranca.tecnico_editar", branch: row.BranchId);
        await SaveAsync(ct);
    }

    private void RequireSecurityTechnicians()
    {
        if (!HasSecurityTechnicians) throw new MissingRecord();
        access.RequireAdmin();
    }

    private async Task<SecurityTechnician> FindSecurityTechnicianAsync(Guid id, CancellationToken ct) =>
        await SecurityTechnicianRows(FilterUnits(null)).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private IQueryable<SecurityTechnician> SecurityTechnicianRows(IReadOnlyList<TeamUnit> units)
    {
        var allowed = units.Select(unit => unit.Id).ToArray();
        return from member in db.Memberships.AsNoTracking()
               join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
               join unit in db.Branches.AsNoTracking() on member.BranchId equals unit.Id
               join credential in db.Credentials.AsNoTracking() on account.Id equals credential.AccountId into credentials
               from credential in credentials.DefaultIfEmpty()
               where member.CompanyId == access.CompanyId && allowed.Contains(member.BranchId) && member.Role == Roles.Technician
               select new SecurityTechnician { Id = member.Id, Branch = unit.Id, Unit = unit.Name, Name = account.Name, Login = credential.Login,
                   Mobile = member.SecurityTechnicianMobile, CpfEnding = member.SecurityTechnicianCpfEnding, Active = member.Active, Version = member.Version };
    }

    internal static string? NormalizeTechnicianMobile(string? input)
    {
        var text = CompanyService.Text(input, "Celular", 30, false);
        if (text.Length == 0) return null;
        if (text.Skip(text.StartsWith('+') ? 1 : 0).All(ch => char.IsAsciiDigit(ch) || ch is ' ' or '(' or ')' or '-' or '.') &&
            ClientDirectory.WhatsAppPhone(text) is { } digits) return "+" + digits;
        throw new InvalidData("Informe um celular com DDD ou código internacional.");
    }

    internal static string? NormalizeTechnicianCpf(string? input)
    {
        var text = CompanyService.Text(input, "CPF", 14, false);
        if (text.Length == 0) return null;
        var digits = CompanyService.TaxId(text);
        if (digits is not { Length: 11 } || digits.All(digit => digit == digits[0]) ||
            digits[9] - '0' != CpfCheckDigit(digits.AsSpan(0, 9)) || digits[10] - '0' != CpfCheckDigit(digits.AsSpan(0, 10)))
            throw new InvalidData("Informe um CPF válido com 11 dígitos.");
        return digits;
    }

    private static int CpfCheckDigit(ReadOnlySpan<char> digits)
    {
        var sum = 0;
        for (var index = 0; index < digits.Length; index++) sum += (digits[index] - '0') * (digits.Length + 1 - index);
        return (sum * 10 % 11) % 10;
    }
}
