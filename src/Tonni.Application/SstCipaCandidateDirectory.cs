using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed record SstCipaCandidateFilter(string? Search, Guid? Employer, Guid? Establishment, string? Status, bool Archived);
public sealed record SstCipaCandidateRow(Guid Id, string Worker, string Registration, ushort Number, DateOnly RegisteredOn, bool Withdrawn,
    Guid CycleId, ushort CycleNumber, string Cycle, string Establishment, string Employer);

public sealed partial class SstCipa
{
    public const string CandidatePath = "/cipa/candidaturas";
    public static IReadOnlyList<string> CandidateStatuses { get; } = ["registradas", "retiradas", "todas"];

    public async Task<SstDirectoryPage<SstCipaCandidateFilter, SstCipaCandidateRow>> CandidateDirectoryAsync(
        SstCipaCandidateFilter input, int page, CancellationToken ct)
    {
        Require();
        var filter = input with { Search = CompanyService.Text(input.Search, "Busca", 150, false), Status = input.Status ?? "registradas" };
        if (!CandidateStatuses.Contains(filter.Status)) throw new InvalidData("Escolha uma situação de candidatura válida.");
        var rows = from candidate in Local(db.SstCipaCandidates).AsNoTracking()
                   join cycle in Cycles.AsNoTracking() on candidate.CycleId equals cycle.Id
                   join site in Local(db.SstEstablishments).AsNoTracking() on cycle.EstablishmentId equals site.Id
                   join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
                   join employer in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on unit.ClientId equals employer.Id
                   where cycle.Active != filter.Archived
                       && (!filter.Employer.HasValue || unit.Id == filter.Employer)
                       && (!filter.Establishment.HasValue || site.Id == filter.Establishment)
                       && (filter.Status == "todas" || candidate.Withdrawn == (filter.Status == "retiradas"))
                   select new { candidate, cycle, Site = site.Name, Employer = employer.Name };
        if (filter.Search is { Length: > 0 } term)
        {
            var code = Tonni.Modules.RecordCode.Parse(term, "CA");
            rows = code.HasValue ? rows.Where(row => row.candidate.Number == code.Value)
                : rows.Where(row => row.candidate.Worker.Contains(term) || row.candidate.Registration.Contains(term) || row.cycle.Title.Contains(term));
        }
        var total = await rows.CountAsync(ct);
        page = Math.Clamp(page, 1, SstDirectoryPagination.Pages(total, PageSize));
        var items = await rows.OrderByDescending(row => row.candidate.RegisteredOn).ThenByDescending(row => row.cycle.Number)
            .ThenBy(row => row.candidate.Number).ThenBy(row => row.candidate.Id).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(row => new SstCipaCandidateRow(row.candidate.Id, row.candidate.Worker, row.candidate.Registration, row.candidate.Number,
                row.candidate.RegisteredOn, row.candidate.Withdrawn, row.cycle.Id, row.cycle.Number, row.cycle.Title, row.Site, row.Employer))
            .ToArrayAsync(ct);
        await AuditAsync(Branch, "sst.cipa_candidaturas_listar", ct);
        return new(filter, page, PageSize, total, items);
    }
}
