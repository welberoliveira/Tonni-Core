using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimatePortal
{
    private sealed record PlaceSource(Guid Id, string Client, string Place);
    private sealed record OrderLocation
    {
        public Guid Id { get; init; }
        public Guid Client { get; init; }
        public ushort Number { get; init; }
        public bool Archived { get; init; }
        public string? AssetPlaceKey { get; init; }
        public Guid? VisitPlace { get; init; }
        public string? AssetSnapshot { get; init; }
    }

    private sealed record OrderDocumentSource
    {
        public Guid Id { get; init; }
        public Guid Order { get; init; }
        public Guid Client { get; init; }
        public string? AssetPlaceKey { get; init; }
        public Guid? VisitPlace { get; init; }
        public ushort Number { get; init; }
        public string Label { get; init; } = "";
        public string Origin { get; init; } = StageOrigin;
        public string? AssetSnapshot { get; init; }
        public DateTimeOffset Date { get; init; }
        public ClimatePortalDocument Choice()
        {
            var asset = AssetSnapshot is null ? null : JsonSerializer.Deserialize<ClimateEquipmentSnapshot>(AssetSnapshot);
            var label = Origin == WarrantyOrigin ? $"{RecordCode.Format(Number, ClimateAftercare.Prefix)} · {Label}"
                : $"{Label} · {RecordCode.Format(Number, RecordCode.OrderPrefix)}";
            return new(Id, Origin, label, asset is null ? "" : $"{asset.Code} · {asset.Model}", Date, Order);
        }
    }

    private IQueryable<OrderLocation> OrderLocations()
    {
        var visits = from visit in Local(db.ClimateVisits).AsNoTracking()
                     join room in Local(db.ClimateRooms).AsNoTracking() on visit.RoomId equals room.Id
                     where visit.Cancelled == null
                     select new { visit.OrderId, room.PlaceId };
        return from order in Local(db.Orders).AsNoTracking()
               join item in Local(db.ClimateOrderEquipment).AsNoTracking()
                   on order.Id equals item.OrderId into assets
               from asset in assets.DefaultIfEmpty()
               join scheduled in visits on order.Id equals scheduled.OrderId into appointments
               from appointment in appointments.DefaultIfEmpty()
               select new OrderLocation { Id = order.Id, Client = order.ClientUnitId, Number = order.SequenceNumber, Archived = order.Archived,
                   AssetPlaceKey = asset == null ? null : EF.Property<string?>(asset, "PlaceKey"),
                   VisitPlace = appointment == null ? null : appointment.PlaceId, AssetSnapshot = asset == null ? null : asset.Snapshot };
    }

    private IQueryable<OrderDocumentSource> StageSources() =>
        from document in Local(db.IssuedStageDocuments).AsNoTracking()
        join order in OrderLocations() on document.OrderId equals order.Id
        where document.Kind == "plano-pmoc" || document.Kind == "relatorio-manutencao"
        select new OrderDocumentSource { Id = document.Id, Order = order.Id, Client = order.Client, Number = order.Number,
            AssetPlaceKey = order.AssetPlaceKey, VisitPlace = order.VisitPlace, Label = document.Name, AssetSnapshot = order.AssetSnapshot,
            Date = document.Issued, Origin = StageOrigin };

    private IQueryable<OrderDocumentSource> WarrantySources() =>
        from warranty in Local(db.ClimateWarranties).AsNoTracking()
        join order in OrderLocations() on warranty.OrderId equals order.Id
        where warranty.Issued != null && warranty.Archived == null && warranty.Pdf != null && !order.Archived
        select new OrderDocumentSource { Id = warranty.Id, Order = order.Id, Client = order.Client, Number = warranty.SequenceNumber,
            AssetPlaceKey = order.AssetPlaceKey, VisitPlace = order.VisitPlace, Label = "Garantia de serviço", AssetSnapshot = order.AssetSnapshot,
            Date = warranty.Issued!.Value, Origin = WarrantyOrigin };

    private static IQueryable<OrderDocumentSource> AtPlace(IQueryable<OrderDocumentSource> records, Guid client, Guid place)
    {
        var key = place.ToString("D");
        return records.Where(row => row.Client == client && (row.AssetPlaceKey == key || row.AssetPlaceKey == null && row.VisitPlace == place));
    }


    private sealed class SitePmocSource
    {
        public Guid Id { get; init; }
        public Guid ClientId { get; init; }
        public Guid PlaceId { get; init; }
        public ushort Number { get; init; }
        public int Revision { get; init; }
        public DateTimeOffset Issued { get; init; }
        public DateOnly ValidUntil { get; init; }
        public ClimatePortalDocument Choice() => new(Id, SitePmocOrigin, $"PMOC · {RecordCode.Format(Number, ClimateSitePmocs.Prefix)} · emissão {Revision}", "", Issued);
    }

    private IQueryable<SitePmocSource> SitePmocSources()
    {
        var today = Today;
        return from edition in Local(db.ClimateSitePmocEditions).AsNoTracking()
               join plan in Local(db.ClimateSitePmocs).AsNoTracking() on edition.PmocId equals plan.Id
               where edition.Revoked == null && edition.ValidUntil >= today && plan.Archived == null
               select new SitePmocSource { Id = edition.Id, ClientId = plan.ClientUnitId, PlaceId = plan.PlaceId, Number = plan.Number,
                   Revision = edition.Revision, Issued = edition.Issued, ValidUntil = edition.ValidUntil };
    }

    private async Task<SitePmocSource> CheckSitePmocAsync(Guid edition, Guid client, Guid place, DateOnly expiry, CancellationToken ct)
    {
        var source = await SitePmocSources().SingleOrDefaultAsync(row => row.Id == edition && row.ClientId == client && row.PlaceId == place, ct)
            ?? throw new InvalidData("O PMOC precisa estar publicado e disponível para este local.");
        if (expiry.Year > 1 && expiry > source.ValidUntil) throw new InvalidData("O link deve expirar até a data de validade do PMOC.");
        return source;
    }

    private async Task<(byte[] Content, string Name)> SitePmocFileAsync(ClimatePortalInput input, CancellationToken ct)
    {
        var source = await CheckSitePmocAsync(input.Document, input.Client, input.Place, input.ExpiresOn, ct);
        var file = await Local(db.ClimateSitePmocEditions).AsNoTracking().Where(row => row.Id == source.Id)
            .Select(row => row.Pdf).SingleAsync(ct);
        return (file, ClimateSitePmocs.FileName(source.Number, source.Revision));
    }

    private Task<bool> SitePmocAvailableAsync(Guid edition, Guid company, Guid branch, Guid client, Guid place, DateOnly day, CancellationToken ct)
    {
        return (from issue in db.ClimateSitePmocEditions.IgnoreQueryFilters().AsNoTracking()
                join plan in db.ClimateSitePmocs.IgnoreQueryFilters().AsNoTracking()
                    on new { issue.CompanyId, issue.BranchId, Id = issue.PmocId } equals new { plan.CompanyId, plan.BranchId, plan.Id }
                where issue.Id == edition && issue.CompanyId == company && issue.BranchId == branch
                    && plan.ClientUnitId == client && plan.PlaceId == place && plan.Archived == null && issue.Revoked == null && issue.ValidUntil >= day
                select issue.Id).AnyAsync(ct);
    }

    private IQueryable<ClimateQuote> QuoteSources()
    {
        var today = Today;
        return Local(db.ClimateQuotes).AsNoTracking().Where(row => row.ValidUntil >= today && (row.Status == ClimateCommercial.Presented
            || row.Status == ClimateCommercial.Approved || row.Status == ClimateCommercial.Converted));
    }

    private IQueryable<ClimateQuote> QuoteSources(Guid client, PlaceSource place)
    {
        var legacyAssets = from asset in Local(db.ClimateEquipment).AsNoTracking()
                           join room in Local(db.ClimateRooms).AsNoTracking() on asset.RoomId equals room.Id
                           where room.PlaceId == place.Id
                           select asset.Id;
        return QuoteSources().Where(row => row.ClientUnitId == client && (row.PlaceId == place.Id || row.PlaceId == null &&
            (row.EquipmentId == null || row.Site == place.Place && legacyAssets.Contains(row.EquipmentId.Value))));
    }

    public async Task<IReadOnlyList<ClimatePortalDocument>> DocumentsAsync(Guid client, Guid placeId, string? search,
        string? includeOrigin, Guid? includeId, CancellationToken ct)
    {
        Require();
        var place = await FindPlaceAsync(client, placeId, ct);
        var term = CompanyService.Text(search, "Busca", 150, false);
        var code = RecordCode.Parse(term, RecordCode.OrderPrefix);
        var stageRows = AtPlace(StageSources(), client, place.Id);
        if (term.Length > 0) stageRows = stageRows.Where(row => row.Label.Contains(term) || row.Number == code);
        var documents = (await stageRows.OrderByDescending(row => row.Date).ThenBy(row => row.Id).Take(60).ToListAsync(ct)).Select(row => row.Choice()).ToList();
        var warranties = AtPlace(WarrantySources(), client, place.Id);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, ClimateAftercare.Prefix);
            warranties = warranties.Where(row => row.Label.Contains(term) || row.Number == number);
        }
        documents.AddRange((await warranties.OrderByDescending(row => row.Date).ThenBy(row => row.Id).Take(60).ToArrayAsync(ct))
            .Select(row => row.Choice()));
        var pmoc = SitePmocSources().Where(row => row.ClientId == client && row.PlaceId == placeId);
        if (term.Length > 0 && !("PMOC".Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            var planNumber = RecordCode.Parse(term, ClimateSitePmocs.Prefix);
            pmoc = pmoc.Where(row => row.Number == planNumber);
        }
        documents.AddRange((await pmoc.OrderByDescending(row => row.Issued).ThenBy(row => row.Id).Take(60).ToArrayAsync(ct))
            .Select(row => row.Choice()));
        if (MayManageQuoteLinks)
        {
            var quoteRows = QuoteSources(client, place);
            if (term.Length > 0)
            {
                var quoteNumber = RecordCode.Parse(term, ClimateCommercial.QuotePrefix);
                quoteRows = quoteRows.Where(row => row.Title.Contains(term) || row.Number == quoteNumber);
            }
            var quotes = await quoteRows.OrderByDescending(row => row.Created).ThenBy(row => row.Id).Take(60)
                .Select(row => new { row.Id, row.Number, row.Title, row.Equipment, row.Created }).ToListAsync(ct);
            documents.AddRange(quotes.Select(row => QuoteChoice(row.Id, row.Number, row.Title, row.Equipment, row.Created)));
        }
        if (includeId is Guid selected && !documents.Any(row => row.Id == selected && row.Origin == includeOrigin))
        {
            try { documents.Add(await FindSourceAsync(new(Guid.Empty, client, placeId, includeOrigin, selected, default), ct)); }
            catch (InvalidData) { }
        }
        return documents.OrderByDescending(row => row.Date).ThenBy(row => row.Label).ToArray();
    }

    public async Task<ClimatePortalSource> OriginAsync(string origin, Guid id, CancellationToken ct)
    {
        Require();
        if (origin is StageOrigin or WarrantyOrigin)
        {
            var sources = origin == WarrantyOrigin ? WarrantySources() : StageSources();
            var row = await sources.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
            var place = Guid.TryParse(row.AssetPlaceKey, out var savedPlace) ? savedPlace : row.VisitPlace;
            if (!place.HasValue) throw new InvalidData("O documento ainda precisa de um equipamento ou visita vinculada a um local para ser compartilhado.");
            await FindPlaceAsync(row.Client, place.Value, ct);
            return new(row.Client, place, origin, id);
        }
        if (origin == SitePmocOrigin)
        {
            var source = await SitePmocSources().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
            await FindPlaceAsync(source.ClientId, source.PlaceId, ct);
            return new(source.ClientId, source.PlaceId, origin, id, source.ValidUntil);
        }
        if (origin == QuoteOrigin)
        {
            RequireQuoteManagement();
            var row = await QuoteSources().Where(row => row.Id == id).Select(row => new { row.ClientUnitId, row.PlaceId, row.ValidUntil })
                .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
            if (row.PlaceId.HasValue) await FindPlaceAsync(row.ClientUnitId, row.PlaceId.Value, ct);
            return new(row.ClientUnitId, row.PlaceId, origin, id, row.ValidUntil);
        }
        throw new MissingRecord();
    }

    public async Task<bool> CanShareWarrantyAsync(Guid id, CancellationToken ct)
    {
        if (!CanManage(access.Unit)) return false;
        var row = await WarrantySources().Where(row => row.Id == id)
            .Select(row => new { row.Client, row.AssetPlaceKey, row.VisitPlace }).SingleOrDefaultAsync(ct);
        if (row is null) return false;
        var place = Guid.TryParse(row.AssetPlaceKey, out var savedPlace) ? savedPlace : row.VisitPlace;
        return place.HasValue && (await PlacesAsync(row.Client, ct)).Any(item => item.Id == place);
    }

    public async Task<HashSet<Guid>> EligibleOrderDocumentsAsync(Guid order, CancellationToken ct)
    {
        Require();
        var sources = await StageSources().Where(row => row.Order == order)
            .Select(row => new { row.Id, row.Client, row.AssetPlaceKey, row.VisitPlace }).ToArrayAsync(ct);
        if (sources.Length == 0) return [];
        var places = (await PlacesAsync(sources[0].Client, ct)).Select(place => place.Id).ToHashSet();
        return sources.Where(row => places.Contains(Guid.TryParse(row.AssetPlaceKey, out var asset) ? asset : row.VisitPlace.GetValueOrDefault()))
            .Select(row => row.Id).ToHashSet();
    }

    private async Task<ClimatePortalDocument> FindSourceAsync(ClimatePortalInput input, CancellationToken ct)
    {
        if (input.Origin is StageOrigin or WarrantyOrigin)
        {
            var sources = input.Origin == WarrantyOrigin ? WarrantySources() : StageSources();
            var row = await AtPlace(sources, input.Client, input.Place).SingleOrDefaultAsync(row => row.Id == input.Document, ct);
            if (row is not null) return row.Choice();
        }
        else if (input.Origin == SitePmocOrigin)
            return (await CheckSitePmocAsync(input.Document, input.Client, input.Place, input.ExpiresOn, ct)).Choice();
        else if (input.Origin == QuoteOrigin)
        {
            RequireQuoteManagement();
            var place = await FindPlaceAsync(input.Client, input.Place, ct);
            var row = await QuoteSources(input.Client, place).Where(row => row.Id == input.Document)
                .Select(row => new { row.Id, row.Number, row.Title, row.Equipment, row.Created, row.ValidUntil }).SingleOrDefaultAsync(ct);
            if (row is not null)
            {
                if (input.ExpiresOn > row.ValidUntil)
                    throw new InvalidData("A validade do link deve terminar até a data de validade do orçamento.");
                return QuoteChoice(row.Id, row.Number, row.Title, row.Equipment, row.Created);
            }
        }
        throw new InvalidData("Selecione um documento publicado para o cliente e o local informados.");
    }

    private async Task<PlaceSource> FindPlaceAsync(Guid clientId, Guid placeId, CancellationToken ct)
    {
        var result = await (from place in Local(db.ClimatePlaces).AsNoTracking()
                            join unit in Local(db.ClientUnits).AsNoTracking() on place.ClientUnitId equals unit.Id
                            join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                            where place.Id == placeId && unit.Id == clientId && place.Active && unit.Active
                            select new PlaceSource(place.Id, client.Name, place.Name)).SingleOrDefaultAsync(ct);
        return result ?? throw new InvalidData("Selecione um local ativo do cliente nesta filial.");
    }

    private static ClimatePortalDocument QuoteChoice(Guid id, ushort number, string title, string equipment, DateTimeOffset date) =>
        new(id, QuoteOrigin, $"{RecordCode.Format(number, ClimateCommercial.QuotePrefix)} · {title}", equipment, date);
}
