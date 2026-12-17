using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed record SstUserDirectoryFilter(Guid? Branch, string? Search, string? Login, string? Name, string? Employer, string? Role,
    bool? Active, string? Order, int? Page, int? Size);

public sealed record SstUserDirectoryRow(TeamMember Member, string? Login, string Employer);

public sealed partial class TeamAdministration
{
    public async Task<SstDirectoryPage<SstUserDirectoryFilter, SstUserDirectoryRow>> SstUsersAsync(SstUserDirectoryFilter input, CancellationToken ct)
    {
        if (product.Slug != "sst") throw new MissingRecord();
        var units = FilterUnits(input.Branch);
        var filter = input with
        {
            Search = CompanyService.Text(input.Search, "Busca", 120, false),
            Login = CompanyService.Text(input.Login, "Login", 254, false),
            Name = CompanyService.Text(input.Name, "Nome", 150, false),
            Employer = CompanyService.Text(input.Employer, "Empregador", 150, false),
            Order = input.Order ?? "nome"
        };
        var size = SstDirectoryPagination.Size(filter.Size);
        var members = MemberRows(units);
        if (!string.IsNullOrEmpty(filter.Role))
        {
            var role = RequireRole(filter.Role);
            members = members.Where(row => row.Role == role);
        }
        if (filter.Active is bool active) members = members.Where(row => row.Active == active);

        var companyId = access.CompanyId;
        var logins = db.Credentials.AsNoTracking().Select(row => new { row.AccountId, row.Login });
        var rows = from member in members
                   join credential in logins on member.Account equals credential.AccountId into credentials
                   from local in credentials.DefaultIfEmpty()
                   from company in db.Companies.AsNoTracking().Where(row => row.Id == companyId)
                   select new { Member = member, Login = local == null ? null : local.Login, Employer = company.Name };
        if (filter.Search is { Length: > 0 } search)
        {
            var loginSearch = search.ToLowerInvariant();
            rows = rows.Where(row => row.Member.Name.Contains(search) || row.Member.Email.Contains(search)
                || row.Employer.Contains(search) || row.Login != null && row.Login.Contains(loginSearch));
        }
        if (filter.Login is { Length: > 0 } login)
        {
            var term = login.ToLowerInvariant();
            rows = rows.Where(row => row.Login != null && row.Login.Contains(term));
        }
        if (filter.Name is { Length: > 0 } name) rows = rows.Where(row => row.Member.Name.Contains(name));
        if (filter.Employer is { Length: > 0 } employer) rows = rows.Where(row => row.Employer.Contains(employer));

        var sorted = filter.Order switch
        {
            "nome" => rows.OrderBy(row => row.Member.Name),
            "-nome" => rows.OrderByDescending(row => row.Member.Name),
            "login" => rows.OrderBy(row => row.Login == null).ThenBy(row => row.Login).ThenBy(row => row.Member.Name),
            "-login" => rows.OrderByDescending(row => row.Login).ThenBy(row => row.Member.Name),
            "empregador" => rows.OrderBy(row => row.Employer).ThenBy(row => row.Member.Name),
            "-empregador" => rows.OrderByDescending(row => row.Employer).ThenBy(row => row.Member.Name),
            _ => throw new InvalidData("Selecione uma ordenação de usuários.")
        };
        var total = await rows.CountAsync(ct);
        var page = Math.Clamp(filter.Page ?? 1, 1, SstDirectoryPagination.Pages(total, size));
        var visible = await sorted.ThenBy(row => row.Member.Unit).ThenBy(row => row.Member.Id)
            .Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        var items = visible.Select(row => new SstUserDirectoryRow(HideClinical(row.Member, units), row.Login, row.Employer)).ToArray();
        var branch = filter.Branch ?? CurrentBranch;
        audit.Log(branch, "sst.equipe.usuarios_listar", branch: branch);
        await SaveAsync(ct);
        return new(filter, page, size, total, items);
    }
}
