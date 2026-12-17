using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarAcceptanceInput(Guid Operation, Guid ProposalRevision, string? Responsible, DateOnly? Day, string? Notes, int Version = 0);
public sealed record SolarAcceptanceBasis(Guid Revision, string ProposalCode, int RevisionNumber, string Title, Guid Order, string OrderCode, string Client,
    string Unit, DateOnly PublishedDay, DateOnly ValidUntil, decimal Total, DateOnly? PriorAcceptance, bool CanEdit);
public sealed record SolarAcceptanceView(Guid Id, Guid Revision, Guid Order, string OrderCode, ushort Number, string ProposalCode, int RevisionNumber,
    string Client, string Responsible, DateOnly Day, string Notes, string? ProofName, int Version, bool Confirmed, bool Pending, bool Current, Guid? Project)
{
    public string Code => RecordCode.Format(Number, "AC");
    public string Status => Confirmed ? "Confirmado" : !Current ? "Revisão substituída" : Pending ? "Aguardando aprovação" : "Em revisão";
}
public sealed record SolarAcceptanceResult(Guid Id, bool Confirmed, bool Pending, bool Held);
public sealed record SolarStageAcceptance(Guid Id, string Code, string Responsible, DateOnly Day, bool Confirmed);

public sealed partial class SolarEngineering
{
    private IQueryable<SolarAcceptance> Acceptances => Within(db.SolarAcceptances);

    private sealed class AcceptanceRow
    {
        public Guid Id { get; init; }
        public Guid Revision { get; init; }
        public Guid Order { get; init; }
        public ushort OrderNumber { get; init; }
        public ushort Number { get; init; }
        public ushort ProposalNumber { get; init; }
        public int RevisionNumber { get; init; }
        public required string ProposalSnapshot { get; init; }
        public required string Responsible { get; init; }
        public DateOnly Day { get; init; }
        public required string Notes { get; init; }
        public string? ProofName { get; init; }
        public int Version { get; init; }
        public bool Confirmed { get; init; }
        public bool Pending { get; init; }
        public bool Current { get; init; }
        public Guid? Project { get; init; }
    }

    private IQueryable<AcceptanceRow> AcceptanceRows() =>
        from row in Acceptances.AsNoTracking()
        join order in VisibleOrders on row.OrderId equals order.Id
        join revision in ProposalRevisions.AsNoTracking() on row.ProposalRevisionId equals revision.Id
        join proposal in Proposals.AsNoTracking() on revision.ProposalId equals proposal.Id
        select new AcceptanceRow
        {
            Id = row.Id, Revision = revision.Id, Order = row.OrderId, OrderNumber = order.SequenceNumber, Number = row.Number,
            ProposalNumber = proposal.Number, RevisionNumber = revision.Number, ProposalSnapshot = revision.Snapshot, Responsible = row.Responsible,
            Day = row.Day, Notes = row.Notes, ProofName = row.ProofName, Version = row.Version, Confirmed = row.EventId != null,
            Pending = db.WorkApprovals.Any(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == row.OrderId
                && item.Stage == "aceite" && item.Approved == null),
            Current = !ProposalRevisions.Any(item => item.OrderId == row.OrderId && item.Active && item.PublishedAt != null && item.Number > revision.Number),
            Project = Within(db.SolarProjects).Where(item => item.AcceptanceId == row.Id).Select(item => (Guid?)item.Id).FirstOrDefault()
        };

    private static SolarAcceptanceView View(AcceptanceRow row) =>
        new(row.Id, row.Revision, row.Order, RecordCode.Format(row.OrderNumber, "OP"), row.Number, RecordCode.Format(row.ProposalNumber, "PS"),
            row.RevisionNumber, ReadProposalSnapshot(row.ProposalSnapshot).Basis.Client, row.Responsible, row.Day, row.Notes, row.ProofName,
            row.Version, row.Confirmed, row.Pending, row.Current, row.Project);

    public async Task<SolarPage<SolarAcceptanceView>> ListAcceptancesAsync(Guid? order, string? search, bool? confirmed, int page, CancellationToken ct)
    {
        RequireComparison();
        if (order.HasValue && !await VisibleOrders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var rows = AcceptanceRows();
        if (order.HasValue) rows = rows.Where(row => row.Order == order);
        if (confirmed.HasValue) rows = rows.Where(row => row.Confirmed == confirmed.Value);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, "AC");
            var proposal = RecordCode.Parse(term, "PS");
            rows = rows.Where(row => row.Number == code || row.ProposalNumber == proposal || row.Responsible.Contains(term));
        }
        var result = await PageAsync(rows.OrderByDescending(row => row.Number), page, ct);
        return new(result.Rows.Select(View).ToArray(), result.More);
    }

    public async Task<SolarAcceptanceView> ReadAcceptanceAsync(Guid id, CancellationToken ct)
    {
        RequireComparison();
        return View(await AcceptanceRows().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord());
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> AcceptanceChoicesAsync(CancellationToken ct)
    {
        RequireComparison();
        var choices = await ProposalRows().Where(row => row.Current && row.Revision.Active && row.Revision.PublishedAt != null
                && row.Revision.RegisteredEventId != null && !Acceptances.Any(item => item.ProposalRevisionId == row.Revision.Id))
            .OrderByDescending(row => row.Sequence).Select(row => new { row.Revision.Id, row.Revision.Number, row.Revision.Title, row.Sequence })
            .ToListAsync(ct);
        return choices.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.Sequence, "PS")} · revisão {row.Number} · {row.Title}")).ToArray();
    }

    public async Task<SolarAcceptanceBasis> AcceptanceBasisAsync(Guid revision, CancellationToken ct)
    {
        RequireComparison();
        var offer = await ReadProposalAsync(revision, ct);
        if (!offer.Current || !offer.Active || !offer.Published.HasValue || !offer.Registered.HasValue)
            throw new InvalidData("Use a revisão vigente já registrada na operação.");
        var order = await work.GetAsync(offer.Order, false, ct);
        DateOnly? prior = null;
        if (offer.Accepted is Guid eventId)
        {
            var entry = order.History.SingleOrDefault(row => row.Id == eventId && row.Stage == "aceite" && !row.Held) ?? throw new MissingRecord();
            prior = DateOnly.ParseExact(WorkService.Parse(entry.Values)["data"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        return new(offer.Id, offer.Code, offer.Number, offer.Title, offer.Order, order.Order.Number, offer.Snapshot.Basis.Client,
            offer.Snapshot.Basis.Unit, DateOnly.FromDateTime(offer.Published.Value.ToOffset(TimeSpan.FromHours(-3)).Date), offer.ValidUntil,
            offer.Total, prior, !order.Order.Archived && !order.Order.Closed.HasValue && (prior.HasValue || order.Next?.Key == "aceite" && order.CanAdvance));
    }

    private static SolarAcceptanceInput AcceptanceInputs(Guid? id, SolarAcceptanceInput input)
    {
        if (input.Day is not { Year: >= 2000 and <= 2100 }) throw new InvalidData("Informe uma data de aceite válida.");
        return input with { Operation = Key(id ?? input.Operation), Responsible = CompanyService.Text(input.Responsible, "Responsável pelo aceite", 150),
            Notes = CompanyService.Text(input.Notes, "Observações do aceite", 1500, false) };
    }

    private static void CheckAcceptance(SolarAcceptanceBasis offer, SolarAcceptanceInput input)
    {
        if (!offer.CanEdit) throw new InvalidData("A operação precisa estar disponível para o aceite.");
        if (input.Day < offer.PublishedDay || input.Day > offer.ValidUntil || input.Day > Today
            || offer.PriorAcceptance.HasValue && input.Day != offer.PriorAcceptance)
            throw new InvalidData("A data deve corresponder ao aceite e estar entre a publicação e a validade da revisão.");
    }

    public async Task<SolarAcceptanceBasis> PreviewAcceptanceAsync(SolarAcceptanceInput input, CancellationToken ct)
    {
        RequireComparison();
        var clean = AcceptanceInputs(null, input);
        var basis = await AcceptanceBasisAsync(clean.ProposalRevision, ct);
        CheckAcceptance(basis, clean);
        return basis;
    }

    public async Task<Guid> SaveAcceptanceAsync(Guid? id, SolarAcceptanceInput input, SolarFileInput? proof, CancellationToken ct)
    {
        RequireComparison();
        var clean = AcceptanceInputs(id, input);
        await LockAsync(ct);
        var found = await AcceptanceRows().SingleOrDefaultAsync(row => row.Id == clean.Operation, ct);
        if (id.HasValue && found is null) throw new MissingRecord();
        var existing = found is null ? null : await Acceptances.SingleAsync(row => row.Id == found.Id, ct);
        var hash = Fingerprint(new { clean, proof?.Name, Content = proof is null ? null : Convert.ToHexString(SHA256.HashData(proof.Content)) });
        if (existing is not null)
        {
            if (!id.HasValue) return Replay(existing.Id, hash, existing.CreateHash);
            CheckVersion(existing.Version, clean.Version);
            if (existing.EventId.HasValue || existing.ProposalRevisionId != clean.ProposalRevision)
                throw new InvalidData("Edite um aceite em revisão, mantendo a proposta de origem.");
        }
        var basis = await AcceptanceBasisAsync(clean.ProposalRevision, ct);
        CheckAcceptance(basis, clean);
        if (existing is null && await Acceptances.AnyAsync(row => row.ProposalRevisionId == clean.ProposalRevision, ct))
            throw new ConcurrentEdit("Esta revisão já tem um aceite registrado.");
        var file = await VerifySolarAttachmentAsync(proof, "O comprovante", ct);
        var record = existing ?? new SolarAcceptance { Id = clean.Operation, CompanyId = Company, BranchId = Branch, OrderId = basis.Order,
            ProposalRevisionId = basis.Revision, CreateHash = hash };
        if (existing is null)
        {
            if (basis.PriorAcceptance.HasValue)
                record.EventId = await ProposalRevisions.Where(row => row.Id == basis.Revision && row.OrderId == basis.Order)
                    .Select(row => row.AcceptedEventId).SingleAsync(ct);
            db.SolarAcceptances.Add(record);
        }
        else record.Version++;
        record.Responsible = clean.Responsible!;
        record.Day = clean.Day!.Value;
        record.Notes = clean.Notes!;
        if (file is not null)
        {
            record.ProofName = file.Name;
            record.ProofMedia = file.Media;
            record.ProofContent = file.Content;
        }
        audit.Log(record.Id, id.HasValue ? "solar.aceite_editar" : "solar.aceite_cadastrar");
        await db.SaveChangesAsync(ct);
        return record.Id;
    }

    public async Task<SolarAcceptanceResult> ConfirmAcceptanceAsync(Guid id, int version, Guid operation, CancellationToken ct)
    {
        RequireComparison();
        await LockAsync(ct);
        var found = await ReadAcceptanceAsync(id, ct);
        if (found.Confirmed) return new(id, true, false, false);
        CheckVersion(found.Version, version);
        var order = await work.GetAsync(found.Order, false, ct);
        if (!found.Current || order.SolarSource?.Proposal?.Id != found.Revision)
            throw new InvalidData("Confirme o aceite da revisão atualmente registrada na operação.");
        var submitted = await work.AdvanceAsync(found.Order, new(Key(operation), order.Order.Version, "aceite",
            new() { ["aceito"] = "true", ["data"] = found.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }), false, ct);
        return new(id, !submitted.AwaitingApproval && !submitted.Held, submitted.AwaitingApproval, submitted.Held);
    }

    public async Task<SolarFile> AcceptanceProofAsync(Guid id, CancellationToken ct)
    {
        await ReadAcceptanceAsync(id, ct);
        var file = await Acceptances.AsNoTracking().Where(row => row.Id == id && row.ProofContent != null)
            .Select(row => new SolarFile(row.ProofName!, row.ProofMedia!, row.ProofContent!)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, "solar.aceite_comprovante");
        await db.SaveChangesAsync(ct);
        return file;
    }
}
