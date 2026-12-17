using Microsoft.EntityFrameworkCore;

namespace Tonni.Application;

public sealed record SstCertificateWorkerSearch(string? Query, bool ByCpf = false, Guid? Employer = null, Guid? Site = null, Guid? Group = null);

public sealed partial class SstCertificates
{
    public async Task<IReadOnlyList<SstChoice>> FindWorkersAsync(SstCertificateWorkerSearch input, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(input.Query, input.ByCpf ? "CPF" : "Busca de trabalhador", input.ByCpf ? 20 : 150);
        if (!input.ByCpf && term.Length < 2) throw new InvalidData("Digite ao menos dois caracteres do nome ou da matrícula.");
        var hash = input.ByCpf ? await structure.LookupCpfHashAsync(term, create: false, ct) : null;
        var workers = from worker in Local(db.SstWorkers).AsNoTracking()
                      join item in Local(db.Catalog).AsNoTracking() on worker.Id equals item.Id
                      join site in Local(db.SstEstablishments).AsNoTracking() on worker.EstablishmentId equals site.Id
                      join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
                      where item.Active && site.Active && unit.Active && (input.Site == null || site.Id == input.Site)
                          && (input.Employer == null || unit.Id == input.Employer)
                          && (input.Group == null || Local(db.SstGroupWorkers).Any(member => member.GroupId == input.Group && member.WorkerId == worker.Id))
                      select new { worker.Id, worker.CpfHash, Site = site, Item = item };
        workers = input.ByCpf
            ? workers.Where(row => hash != null && row.CpfHash == hash)
            : workers.Where(row => row.Item.Name.Contains(term) || row.Item.Code.Contains(term));
        var results = await workers.OrderBy(row => row.Item.Name).ThenBy(row => row.Item.Code).ThenBy(row => row.Id).Take(50)
            .Select(row => new SstChoice(row.Id, row.Item.Code + " · " + row.Item.Name + " · " + row.Site.Name, row.Site.Id)).ToArrayAsync(ct);
        await AuditAsync(Branch, input.ByCpf ? "sst.atestado_buscar_trabalhador_cpf" : "sst.atestado_buscar_trabalhador", ct);
        return results;
    }
}
