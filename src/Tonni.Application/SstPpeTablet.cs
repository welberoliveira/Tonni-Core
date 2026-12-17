using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstPpeTabletWorker(Guid Id, string Name, string Registration, string Employer, string Establishment, bool CanReceive);
public sealed record SstPpeTabletSearch(IReadOnlyList<SstPpeTabletWorker> Workers, bool HasMore);
public sealed record SstPpeTabletMovement(Guid Id, ushort Number, string Equipment, string Approval, string Batch, int Quantity, DateOnly DeliveredOn,
    string Status, bool MayEdit, bool MayReturn, bool IsPpe);
public sealed record SstPpeTabletRecord(SstPpeTabletWorker Worker, IReadOnlyList<SstPpeTabletMovement> Movements, bool HasMore);

public sealed partial class SstPpe
{
    public const string TabletPath = "/epis/tablet";
    public const int TabletSearchLimit = 20;

    private IQueryable<TabletCandidate> TabletCandidates =>
        from worker in Local(db.SstWorkers).AsNoTracking()
        join item in Local(db.Catalog).AsNoTracking() on worker.Id equals item.Id
        join site in Local(db.SstEstablishments).AsNoTracking() on worker.EstablishmentId equals site.Id
        join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
        join employer in db.Clients.AsNoTracking().Where(row => row.CompanyId == Company) on unit.ClientId equals employer.Id
        select new TabletCandidate
        {
            Id = item.Id, Name = item.Name, Registration = item.Code, Employer = employer.Name, Establishment = site.Name,
            CpfHash = worker.CpfHash, CanReceive = item.Active && site.Active && unit.Active
        };

    private sealed class TabletCandidate
    {
        public string? CpfHash { get; init; }
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public required string Registration { get; init; }
        public required string Employer { get; init; }
        public required string Establishment { get; init; }
        public bool CanReceive { get; init; }
        public SstPpeTabletWorker Display() => new(Id, Name, Registration, Employer, Establishment, CanReceive);
    }

    public async Task<SstPpeTabletSearch> FindTabletWorkersAsync(string? search, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Nome ou CPF", 150);
        var cpf = term.All(character => char.IsAsciiDigit(character) || character is '.' or '-' or ' ');
        var rows = TabletCandidates.Where(row => row.CanReceive
            || Local(db.SstPpeDeliveries).Any(delivery => delivery.WorkerId == row.Id && delivery.Status == InUse));
        if (cpf)
        {
            var hash = await structure.LookupCpfHashAsync(term, create: false, ct);
            rows = rows.Where(row => hash != null && row.CpfHash == hash);
        }
        else
        {
            if (term.Count(char.IsLetter) < 2) throw new InvalidData("Informe pelo menos duas letras do nome ou o CPF completo.");
            rows = rows.Where(row => row.Name.Contains(term));
        }
        var workers = await rows.OrderBy(row => row.Name).ThenBy(row => row.Establishment)
            .ThenBy(row => row.Id).Take(TabletSearchLimit + 1).ToArrayAsync(ct);
        audit.Log(Branch, "sst.epi_tablet_buscar", detail: cpf ? "CPF" : "Nome");
        await db.SaveChangesAsync(ct);
        return new(workers.Take(TabletSearchLimit).Select(row => row.Display()).ToArray(), workers.Length > TabletSearchLimit);
    }

    public async Task<SstPpeTabletWorker> TabletWorkerAsync(Guid id, CancellationToken ct)
    {
        Require();
        var worker = await TabletCandidates.SingleOrDefaultAsync(row => row.Id == id && (row.CanReceive
            || Local(db.SstPpeDeliveries).Any(delivery => delivery.WorkerId == id && delivery.ConfirmedAt != null)), ct) ?? throw new MissingRecord();
        return worker.Display();
    }

    public async Task<SstPpeTabletRecord> TabletRecordAsync(Guid id, int page, CancellationToken ct)
    {
        var worker = await TabletWorkerAsync(id, ct);
        var administrator = Administrator;
        var author = access.User.Id;
        var movements = await Local(db.SstPpeDeliveries).AsNoTracking().Where(row => row.WorkerId == id && row.Status != Canceled)
            .OrderByDescending(row => row.Status == InUse).ThenByDescending(row => row.Status == Pending)
            .ThenByDescending(row => row.DeliveredOn).ThenByDescending(row => row.Number).Skip(Offset(page)).Take(PageSize + 1)
            .Select(row => new SstPpeTabletMovement(row.Id, row.Number, row.Equipment, row.Approval, row.Batch, row.Quantity, row.DeliveredOn,
                row.Status, worker.CanReceive && row.Status == Pending && (administrator || row.AuthorId == author), administrator && row.Status == InUse, row.IsPpe))
            .ToArrayAsync(ct);
        await AuditAsync(id, "sst.epi_tablet_consultar", ct);
        return new(worker, movements.Take(PageSize).ToArray(), movements.Length > PageSize);
    }
}
