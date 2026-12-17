using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalCatalogRequestInput(Guid Operation, Guid Listing, DateOnly? From, DateOnly? Until,
    string? Customer, string? Phone, string? Site, string? Notes);
public sealed record RentalCatalogEstimate(string Equipment, DateOnly From, DateOnly Until, bool Available, decimal? Amount, string Revision);
public sealed record RentalCatalogRequestRow(Guid Id, string Code, string Equipment, string Customer, DateOnly From, DateOnly Until,
    decimal? Estimate, string Status, DateTimeOffset Created);
public sealed record RentalCatalogRequestDetail(RentalCatalogRequestRow Row, Guid Asset, string Phone, string Site, string Notes, int Version, Guid? Quote,
    string Rejection, DateTimeOffset? Decided, Guid? Client);
public sealed record RentalCatalogRequestPage(IReadOnlyList<RentalCatalogRequestRow> Rows, int Page, bool More);
public sealed record RentalCatalogPreparation(Guid Client, int Version, string? PricingProof = null);

public sealed partial class RentalPublicCatalog
{
    public const string Awaiting = "Aguardando";
    public const string Quoted = "Orçamento gerado";
    public const string Rejected = "Recusada";
    public static IReadOnlyList<string> RequestStates { get; } = [Awaiting, Quoted, Rejected];
    private IQueryable<RentalPublicRequest> Requests => db.RentalPublicRequests.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private static string Protocol(RentalPublicRequest row) => RecordCode.Format(row.Number, "SC");

    public async Task<RentalCatalogEstimate> PreviewRequestAsync(Guid key, RentalCatalogRequestInput input, CancellationToken ct)
    {
        var publication = await PublicContextAsync(key, ct);
        var (preview, _) = await EstimateAsync(publication, Normalize(input), ct);
        return preview;
    }

    public async Task<string> SubmitAsync(Guid key, RentalCatalogRequestInput input, string revision, CancellationToken ct)
    {
        var clean = Normalize(input);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var publication = await PublicContextAsync(key, ct);
        if (!await DbScope.LockActiveBranchAsync(db, publication.CompanyId, publication.BranchId, ct)) throw new MissingRecord();
        publication = await PublicContextAsync(key, ct);
        var hash = RentalPricing.Hash(clean);
        var previous = await db.RentalPublicRequests.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == publication.CompanyId
            && row.BranchId == publication.BranchId && row.PublicationId == publication.Id && row.OperationId == clean.Operation, ct);
        if (previous is not null)
            return previous.SubmissionHash == hash ? Protocol(previous) : throw new ConcurrentEdit("Esta solicitação já foi enviada. Abra uma nova.");
        var (preview, chosen) = await EstimateAsync(publication, clean, ct);
        if (!preview.Available || preview.Revision != revision)
            throw new ConcurrentEdit("A solicitação, o preço ou a disponibilidade mudou. Confira uma nova prévia.");
        var row = new RentalPublicRequest
        {
            CompanyId = publication.CompanyId, BranchId = publication.BranchId, PublicationId = publication.Id, AssetId = chosen,
            OperationId = clean.Operation, Equipment = preview.Equipment, Customer = clean.Customer!, Phone = clean.Phone!, Site = clean.Site!,
            Notes = clean.Notes!, Starts = preview.From, Ends = preview.Until, Estimate = preview.Amount, SubmissionHash = hash, Created = DateTimeOffset.UtcNow
        };
        db.RentalPublicRequests.Add(row);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Protocol(row);
    }

    private static RentalCatalogRequestInput Normalize(RentalCatalogRequestInput data)
    {
        if (data.Operation == Guid.Empty || data.Listing == Guid.Empty) throw new InvalidData("Selecione um equipamento do catálogo.");
        if (data.From is not DateOnly first || data.Until is not DateOnly last || first < RentalAvailability.Today || last <= first
            || last.Year > 2100 || last.DayNumber - first.DayNumber > 365)
            throw new InvalidData("Informe um período futuro ou a partir de hoje, de 1 a 365 dias.");
        var phone = CompanyService.Text(data.Phone, "Telefone para retorno", 30);
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length is < 10 or > 15 || phone.Any(ch => !char.IsAsciiDigit(ch) && ch is not (' ' or '-' or '+' or '(' or ')')))
            throw new InvalidData("Informe um telefone com DDD.");
        return data with { Customer = CompanyService.Text(data.Customer, "Nome", 150), Phone = digits,
            Site = CompanyService.Text(data.Site, "Local da obra ou de uso", 300), Notes = CompanyService.Text(data.Notes, "Observações", 1000, false) };
    }

    private async Task<(RentalCatalogEstimate Preview, Guid Asset)> EstimateAsync(RentalPublication publication, RentalCatalogRequestInput input,
        CancellationToken ct)
    {
        var chosen = await FindPublishedAsync(publication, input.Listing, ct);
        var from = input.From!.Value;
        var until = input.Until!.Value;
        var rate = await RentalPricing.EffectiveRates(db, publication.CompanyId, publication.BranchId, from, [chosen.Asset.Id])
            .SingleOrDefaultAsync(ct);
        var amount = rate is null ? null : (decimal?)RentalPricing.Calculate(rate, until.DayNumber - from.DayNumber).Subtotal;
        var available = await AvailableAsync(publication, chosen.Asset.Code, from, until, ct);
        var stamp = RentalPricing.Hash(new { Publication = publication.Id, publication.Version, ListingVersion = chosen.Listing.Version,
            Equipment = chosen.Asset.Name, Rate = rate?.Id, RateVersion = rate?.Version, amount, available, input });
        return (new(chosen.Asset.Name, from, until, available, amount, stamp), chosen.Asset.Id);
    }

    private static RentalCatalogRequestRow DescribeRequest(RentalPublicRequest row) =>
        new(row.Id, Protocol(row), row.Equipment, row.Customer, row.Starts, row.Ends, row.Estimate,
            row.QuoteId.HasValue ? Quoted : row.Decided.HasValue ? Rejected : Awaiting, row.Created);

    public async Task<RentalCatalogRequestPage> ListRequestsAsync(string? search, string? state, int page, CancellationToken ct)
    {
        Require();
        var query = state switch
        {
            null or "" => Requests.AsNoTracking(),
            Awaiting => Requests.AsNoTracking().Where(row => row.Decided == null),
            Quoted => Requests.AsNoTracking().Where(row => row.QuoteId != null),
            Rejected => Requests.AsNoTracking().Where(row => row.Decided != null && row.QuoteId == null),
            _ => throw new InvalidData("Selecione uma situação disponível.")
        };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "SC");
            query = query.Where(row => row.Number == number || row.Equipment.Contains(term) || row.Customer.Contains(term));
        }
        page = Math.Clamp(page, 1, 2200);
        var rows = await query.OrderByDescending(row => row.Number).Skip((page - 1) * RentalAvailability.PageSize)
            .Take(RentalAvailability.PageSize + 1).ToListAsync(ct);
        return new(rows.Take(RentalAvailability.PageSize).Select(DescribeRequest).ToArray(), page, rows.Count > RentalAvailability.PageSize);
    }

    public async Task<RentalCatalogRequestDetail> ReadRequestAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Requests.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "locacao.catalogo_solicitacao_consultar");
        await db.SaveChangesAsync(ct);
        return new(DescribeRequest(row), row.AssetId, row.Phone, row.Site, row.Notes, row.Version, row.QuoteId, row.Rejection, row.Decided, row.ClientUnitId);
    }

    public async Task<Guid> RegisterClientAsync(Guid id, int version, ClientInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        access.Require(Permission.Clients);
        var row = await Requests.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        CheckRequest(row, version);
        if (row.ClientUnitId.HasValue) throw new InvalidData("A solicitação já tem um cliente vinculado.");
        var clients = new CompanyService(db, access, audit);
        var client = await clients.AddClientAsync(input, ct, preserveExistingBranchDetails: true);
        row.ClientUnitId = client;
        row.Version++;
        audit.Log(id, "locacao.catalogo_solicitacao_cliente");
        await db.SaveChangesAsync(ct);
        return client;
    }

    public Task<IReadOnlyList<ClientOption>> ClientsAsync(CancellationToken ct)
    {
        Require();
        return quotes.ClientsAsync(ct);
    }

    public async Task<RentalQuotePreview> PreviewPreparationAsync(Guid id, RentalCatalogPreparation input, CancellationToken ct)
    {
        Require();
        var row = await Requests.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        CheckRequest(row, input.Version);
        return await quotes.PreviewAsync(null, QuoteInput(row, input), ct);
    }

    private static void CheckRequest(RentalPublicRequest row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Decided.HasValue) throw new InvalidData("A solicitação já foi decidida.");
    }

    private static RentalQuoteInput QuoteInput(RentalPublicRequest row, RentalCatalogPreparation input)
    {
        if (row.Starts < RentalAvailability.Today) throw new InvalidData("O período solicitado já começou. Confira novas datas com o cliente.");
        var title = $"Solicitação {Protocol(row)} · {row.Equipment}";
        return new(Guid.NewGuid(), input.Client, null, title[..Math.Min(150, title.Length)], row.Site, row.Starts, row.Ends, [row.AssetId], null,
            null, null, false, row.Notes, PricingProof: input.PricingProof);
    }

    public async Task<Guid> GenerateQuoteAsync(Guid id, RentalCatalogPreparation input, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Requests.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.QuoteId is Guid prior && row.ClientUnitId == input.Client && row.Version - 1 == input.Version) return prior;
        CheckRequest(row, input.Version);
        if (string.IsNullOrWhiteSpace(input.PricingProof)) throw new InvalidData("Confira a prévia do orçamento antes de gerar.");
        var data = QuoteInput(row, input);
        var preview = await quotes.PreviewAsync(null, data, ct);
        if (preview.Conflicts.Count != 0) throw new ConcurrentEdit("A disponibilidade mudou. Confira o equipamento antes de gerar o orçamento.");
        row.QuoteId = await quotes.SaveAsync(null, data, ct);
        row.ClientUnitId = input.Client;
        row.DecidedBy = access.User.Id;
        row.Decided = DateTimeOffset.UtcNow;
        row.Version++;
        audit.Log(id, "locacao.catalogo_solicitacao_orcar");
        await db.SaveChangesAsync(ct);
        return row.QuoteId.Value;
    }

    public async Task RejectAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Requests.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var note = CompanyService.Text(reason, "Motivo da recusa", 300);
        if (row.Decided.HasValue && row.QuoteId is null && row.Rejection == note && row.Version - 1 == version) return;
        CheckRequest(row, version);
        row.Rejection = note;
        row.Decided = DateTimeOffset.UtcNow;
        row.DecidedBy = access.User.Id;
        row.Version++;
        audit.Log(id, "locacao.catalogo_solicitacao_recusar");
        await db.SaveChangesAsync(ct);
    }
}
