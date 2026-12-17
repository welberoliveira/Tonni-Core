using System.Data;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimatePortalInput(Guid Operation, Guid Client, Guid Place, string? Origin, Guid Document, DateOnly ExpiresOn, int Version = 0);
public sealed record ClimatePortalPlace(Guid Id, Guid Client, string Name);
public sealed record ClimatePortalDocument(Guid Id, string Origin, string Label, string Equipment, DateTimeOffset Date, Guid? OrderId = null);
public sealed record ClimatePortalSource(Guid Client, Guid? Place, string Origin, Guid Document, DateOnly? MaximumExpiry = null);
public sealed record ClimatePortalPreview(string Client, string Place, string Document, string Equipment, DateOnly ExpiresOn,
    ClimateQuotePaymentView? Payment = null, ClimateQuotePresentation? Presentation = null);
public sealed record ClimatePortalCreated(Guid Id, string Secret);
public sealed record ClimatePortalRow
{
    public Guid Id { get; init; }
    public Guid ClientId { get; init; }
    public Guid PlaceId { get; init; }
    public Guid? StageDocumentId { get; init; }
    public Guid? QuoteId { get; init; }
    public Guid? WarrantyId { get; init; }
    public Guid? SitePmocEditionId { get; init; }
    public string Origin => QuoteId.HasValue ? ClimatePortal.QuoteOrigin : WarrantyId.HasValue ? ClimatePortal.WarrantyOrigin
        : SitePmocEditionId.HasValue ? ClimatePortal.SitePmocOrigin : ClimatePortal.StageOrigin;
    public Guid SourceId => (QuoteId ?? WarrantyId ?? SitePmocEditionId ?? StageDocumentId)!.Value;
    public ushort Number { get; init; }
    public string Code => RecordCode.Format(Number, ClimatePortal.CodePrefix);
    public string Client { get; init; } = "";
    public string Place { get; init; } = "";
    public string Document { get; init; } = "";
    public string Equipment { get; init; } = "";
    public DateOnly ExpiresOn { get; init; }
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset? RevokedAt { get; init; }
    public int Version { get; init; }
    public string Status => RevokedAt.HasValue ? ClimatePortal.Revoked : ExpiresOn < ClimatePortal.Today ? ClimatePortal.Expired : ClimatePortal.Active;
    public ClimatePortalPreview Preview => new(Client, Place, Document, Equipment, ExpiresOn);
}

public sealed partial class ClimatePortal(TonniDb db, Access access, AccessService audit, Product product, CompanyService company,
    StageDocuments stageDocuments, ClimateCommercial commercial, ClimateQuotePayments? payments = null)
{
    public const string Title = "Portal e documentos do cliente";
    public const string Path = "/portal-cliente";
    public const string PublicPath = "/documentos-cliente";
    public const string CodePrefix = "DC";
    public const string StageOrigin = "documento";
    public const string QuoteOrigin = "orcamento";
    public const string WarrantyOrigin = "garantia";
    public const string SitePmocOrigin = "pmoc-local";
    public const string Active = "Ativo";
    public const string Expired = "Expirado";
    public const string Revoked = "Revogado";
    public const int PageSize = 25;
    public static DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations);
    public bool MayManageQuoteLinks => ClimatePermissions.CanManageQuotes(access.Unit);
    private bool MayReadQuoteLinks => ClimatePermissions.CanReadQuotes(access.Unit);

    private void RequireQuoteManagement()
    {
        if (!MayManageQuoteLinks) throw new AccessDenied();
    }
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    public void Require()
    {
        EnsureProduct();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    private void EnsureProduct()
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
    }

    private IQueryable<T> Local<T>(IQueryable<T> source) where T : class, IBranchRecord =>
        source.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<ClimatePortalLink> Links => Local(db.ClimatePortalLinks);
    private IQueryable<ClimatePortalRow> Rows => (MayReadQuoteLinks ? Links : Links.Where(row => row.QuoteId == null))
        .AsNoTracking().Select(row => new ClimatePortalRow
    {
        Id = row.Id, ClientId = row.ClientUnitId, PlaceId = row.PlaceId, StageDocumentId = row.StageDocumentId, QuoteId = row.QuoteId, WarrantyId = row.WarrantyId,
        SitePmocEditionId = row.SitePmocEditionId, Number = row.Number, Client = row.Client, Place = row.Place, Document = row.Document, Equipment = row.Equipment,
        ExpiresOn = row.ExpiresOn, Created = row.Created, RevokedAt = row.RevokedAt, Version = row.Version
    });

    public async Task<ClimateCommercialPage<ClimatePortalRow>> ListAsync(string? search, string? status, Guid? client, Guid? place, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = Rows;
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, CodePrefix);
            rows = rows.Where(row => row.Number == number || row.Client.Contains(term) || row.Place.Contains(term) || row.Document.Contains(term));
        }
        if (client.HasValue) rows = rows.Where(row => row.ClientId == client);
        if (place.HasValue) rows = rows.Where(row => row.PlaceId == place);
        var today = Today;
        rows = status switch
        {
            Active => rows.Where(row => row.RevokedAt == null && row.ExpiresOn >= today),
            Expired => rows.Where(row => row.RevokedAt == null && row.ExpiresOn < today),
            Revoked => rows.Where(row => row.RevokedAt != null),
            _ => rows
        };
        var pageRows = await rows.OrderByDescending(row => row.Number).Skip((Math.Clamp(page, 1, 3000) - 1) * PageSize)
            .Take(PageSize + 1).ToListAsync(ct);
        return new(pageRows.Take(PageSize).ToArray(), pageRows.Count > PageSize);
    }

    public async Task<ClimatePortalRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public Task<IReadOnlyList<ClientOption>> ClientsAsync(CancellationToken ct)
    {
        Require();
        return company.OperationClientsAsync(ct);
    }

    public async Task<IReadOnlyList<ClimatePortalPlace>> PlacesAsync(Guid client, CancellationToken ct)
    {
        Require();
        var active = Local(db.ClientUnits).Where(row => row.Id == client && row.Active);
        return await Local(db.ClimatePlaces).AsNoTracking().Where(row => row.ClientUnitId == client && row.Active && active.Any())
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new ClimatePortalPlace(row.Id, row.ClientUnitId, row.Name)).ToArrayAsync(ct);
    }

    public async Task<ClimatePortalPreview> PreviewAsync(Guid? id, ClimatePortalInput input, CancellationToken ct)
    {
        Require();
        ValidateExpiry(input.ExpiresOn);
        if (id.HasValue)
        {
            var link = await ReadAsync(id.Value, ct);
            EnsureEdit(link, input);
            await FindPlaceAsync(link.ClientId, link.PlaceId, ct);
            if (link.SitePmocEditionId is Guid edition) await CheckSitePmocAsync(edition, link.ClientId, link.PlaceId, input.ExpiresOn, ct);
            if (link.QuoteId.HasValue) await FindSourceAsync(input, ct);
            return link.Preview with { ExpiresOn = input.ExpiresOn };
        }
        var place = await FindPlaceAsync(input.Client, input.Place, ct);
        var document = await FindSourceAsync(input, ct);
        return new(place.Client, place.Place, document.Label, document.Equipment, input.ExpiresOn);
    }

    public async Task<ClimatePortalCreated?> SaveAsync(Guid? id, ClimatePortalInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        ValidateExpiry(input.ExpiresOn);
        if (id is Guid key)
        {
            var current = await ReadAsync(key, ct);
            EnsureEdit(current, input);
            await FindPlaceAsync(current.ClientId, current.PlaceId, ct);
            var row = await FindLinkAsync(key, ct);
            if (row.SitePmocEditionId is Guid edition) await CheckSitePmocAsync(edition, row.ClientUnitId, row.PlaceId, input.ExpiresOn, ct);
            if (row.QuoteId.HasValue) await FindSourceAsync(input, ct);
            if (row.ExpiresOn == input.ExpiresOn) return null;
            row.ExpiresOn = input.ExpiresOn;
            row.Version++;
            audit.Log(row.Id, "clima.portal_editar");
            await db.SaveChangesAsync(ct);
            return null;
        }
        if (input.Operation == Guid.Empty) throw new InvalidData("Reabra o formulário para gerar o link.");
        if (await Links.AnyAsync(row => row.Id == input.Operation, ct)) throw new ConcurrentEdit("Este link já foi criado. Gere uma nova chave na ficha do link.");
        var place = await FindPlaceAsync(input.Client, input.Place, ct);
        var source = await FindSourceAsync(input, ct);
        var quote = source.Origin == QuoteOrigin ? await commercial.QuotePdfWithPaymentAsync(source.Id, ct) : null;
        var file = source.Origin switch
        {
            SitePmocOrigin => await SitePmocFileAsync(input, ct),
            WarrantyOrigin => await new ClimateAftercare(db, access, audit, product).PdfAsync(source.Id, ct),
            StageOrigin when source.OrderId is Guid order => await stageDocuments.DownloadAsync(order, source.Id, ct),
            QuoteOrigin when quote is not null => (Content: quote.Content, Name: quote.Name),
            _ => throw new MissingRecord()
        };
        if (file.Content.Length > 8 * 1024 * 1024) throw new InvalidData("O PDF excede o limite de 8 MB do portal.");
        var sequence = await Links.MaxAsync(row => (ushort?)row.Number, ct);
        if (sequence == ushort.MaxValue) throw new InvalidData("A sequência de protocolos desta filial atingiu o limite.");
        var secret = NewSecret();
        var link = new ClimatePortalLink { Id = input.Operation, CompanyId = Company, BranchId = Branch, ClientUnitId = input.Client, PlaceId = input.Place,
            StageDocumentId = source.Origin == StageOrigin ? source.Id : null, QuoteId = source.Origin == QuoteOrigin ? source.Id : null,
            WarrantyId = source.Origin == WarrantyOrigin ? source.Id : null,
            SitePmocEditionId = source.Origin == SitePmocOrigin ? source.Id : null,
            PaymentPresentation = quote?.Payment is { } terms && (terms.Pix is not null || terms.Card.Count > 0) ? terms.Presentation : null,
            PixRevision = quote?.Payment?.Pix?.Revision,
            AuthorId = access.User.Id, Number = (ushort)(sequence.GetValueOrDefault() + 1), SecretHash = Digest(secret),
            Client = place.Client, Place = place.Place, Document = source.Label, Equipment = source.Equipment, FileName = file.Name,
            Pdf = file.Content, ExpiresOn = input.ExpiresOn, Created = DateTimeOffset.UtcNow };
        db.ClimatePortalLinks.Add(link);
        audit.Log(link.Id, "clima.portal_criar");
        await db.SaveChangesAsync(ct);
        return new(link.Id, secret);
    }

    public async Task<ClimatePortalCreated> RotateAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindLinkAsync(id, ct);
        if (row.QuoteId.HasValue) RequireQuoteManagement();
        CheckVersion(row, version);
        if (row.RevokedAt.HasValue || row.ExpiresOn < Today) throw new InvalidData("Gere outro link para um acesso revogado ou expirado.");
        await FindPlaceAsync(row.ClientUnitId, row.PlaceId, ct);
        if (row.SitePmocEditionId is Guid edition) await CheckSitePmocAsync(edition, row.ClientUnitId, row.PlaceId, row.ExpiresOn, ct);
        if (row.QuoteId is Guid quote) await FindSourceAsync(new(Guid.Empty, row.ClientUnitId, row.PlaceId, QuoteOrigin, quote, row.ExpiresOn), ct);
        var secret = NewSecret();
        row.SecretHash = Digest(secret);
        row.Version++;
        audit.Log(id, "clima.portal_renovar_chave");
        await db.SaveChangesAsync(ct);
        return new(id, secret);
    }

    public async Task RevokeAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindLinkAsync(id, ct);
        if (row.QuoteId.HasValue) RequireQuoteManagement();
        CheckVersion(row, version);
        if (row.RevokedAt.HasValue) return;
        row.RevokedAt = DateTimeOffset.UtcNow;
        row.Version++;
        audit.Log(id, "clima.portal_revogar");
        await db.SaveChangesAsync(ct);
    }

    public Task<ClimatePortalPreview> AccessAsync(string? secret, CancellationToken ct) => PublicReadAsync(secret, false,
        link => link.Select(row => new ClimatePortalPreview(row.Client, row.Place, row.Document, row.Equipment, row.ExpiresOn, null, null)), ct,
        (preview, terms, presentation) => preview with { Payment = terms, Presentation = presentation });

    public Task<ClimatePortalFile> DownloadAsync(string? secret, CancellationToken ct) => PublicReadAsync(secret, true,
        link => link.Select(row => new ClimatePortalFile(row.Pdf, row.FileName)), ct);

    private async Task<T> PublicReadAsync<T>(string? secret, bool file, Func<IQueryable<ClimatePortalLink>, IQueryable<T>> select,
        CancellationToken ct, Func<T, ClimateQuotePaymentView?, ClimateQuotePresentation?, T>? enrich = null) where T : class
    {
        EnsureProduct();
        if (secret is not { Length: 64 } || !secret.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')) throw new MissingRecord();
        var hash = Digest(secret);
        var today = Today;
        var links = db.ClimatePortalLinks.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.SecretHash == hash && row.RevokedAt == null && row.ExpiresOn >= today);
        var target = await links.Select(row => new { row.Id, row.CompanyId, row.BranchId, row.PlaceId, row.ClientUnitId, row.WarrantyId,
            row.QuoteId, row.SitePmocEditionId, row.PaymentPresentation, row.PixRevision }).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
        await using var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, target.CompanyId, target.BranchId, ct, shared: true)) throw new MissingRecord();
        var client = await db.ClientUnits.IgnoreQueryFilters().AnyAsync(row => row.Active && row.Id == target.ClientUnitId && row.CompanyId == target.CompanyId
            && row.BranchId == target.BranchId, ct);
        if (!client || !await db.ClimatePlaces.IgnoreQueryFilters().AnyAsync(row => row.Active && row.Id == target.PlaceId && row.CompanyId == target.CompanyId
            && row.BranchId == target.BranchId && row.ClientUnitId == target.ClientUnitId, ct)) throw new MissingRecord();
        if (target.WarrantyId is Guid warrantyId)
        {
            var eligible = from warranty in db.ClimateWarranties.IgnoreQueryFilters()
                           join order in db.Orders.IgnoreQueryFilters() on new { warranty.CompanyId, warranty.BranchId, Id = warranty.OrderId }
                               equals new { order.CompanyId, order.BranchId, order.Id }
                           where warranty.Id == warrantyId && warranty.CompanyId == target.CompanyId && warranty.BranchId == target.BranchId
                               && warranty.Issued != null && warranty.Pdf != null && warranty.Archived == null
                               && !order.Archived && order.ClientUnitId == target.ClientUnitId
                           select warranty.Id;
            if (!await eligible.AnyAsync(ct)) throw new MissingRecord();
        }
        if (target.SitePmocEditionId is Guid siteEdition && !await SitePmocAvailableAsync(siteEdition,
            target.CompanyId, target.BranchId, target.ClientUnitId, target.PlaceId, today, ct)) throw new MissingRecord();
        ClimateQuotePaymentView? terms = null;
        ClimateQuotePresentation? quotePresentation = null;
        if (target.QuoteId is Guid quoteId)
        {
            var quote = await db.ClimateQuotes.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.Id == quoteId
                && row.CompanyId == target.CompanyId && row.BranchId == target.BranchId && row.ClientUnitId == target.ClientUnitId
                && (row.PlaceId == null || row.PlaceId == target.PlaceId) && row.ValidUntil >= today && (row.Status == ClimateCommercial.Presented
                    || row.Status == ClimateCommercial.Approved || row.Status == ClimateCommercial.Converted), ct) ?? throw new MissingRecord();
            if (!file) quotePresentation = ClimateCommercial.ReadPresentation(quote);
            if (target.PaymentPresentation is Guid presentation)
            {
                terms = payments is null ? null : await payments.ForQuoteAsync(quote, ct);
                if (terms is null || terms.Presentation != presentation || target.PixRevision != terms.Pix?.Revision) throw new MissingRecord();
            }
        }
        var result = await select(links.Where(row => row.Id == target.Id && row.CompanyId == target.CompanyId && row.BranchId == target.BranchId))
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        db.Audit.Add(new Audit { CompanyId = target.CompanyId, BranchId = target.BranchId, EntityId = target.Id, ActorId = Guid.Empty,
            Action = file ? "clima.portal_baixar" : "clima.portal_acessar", Result = "permitido", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return enrich is null ? result : enrich(result, terms, quotePresentation);
    }

    private void EnsureEdit(ClimatePortalRow link, ClimatePortalInput input)
    {
        if (link.QuoteId.HasValue) RequireQuoteManagement();
        if (link.Version != input.Version) throw new ConcurrentEdit();
        if (link.RevokedAt.HasValue || link.ExpiresOn < Today) throw new InvalidData("Emita outro link para um acesso revogado ou expirado.");
        if (input.Client != link.ClientId || input.Place != link.PlaceId || input.Origin != link.Origin || input.Document != link.SourceId)
            throw new InvalidData("O cliente, o local e o PDF são definidos na emissão do link.");
    }

    // Archive operations hold the same branch lock as link creation and renewal.
    internal static async Task RevokeWarrantyLinksAsync(TonniDb db, Access access, AccessService audit, Guid order, CancellationToken ct)
    {
        var company = access.CompanyId;
        var branch = access.BranchId;
        var links = db.ClimatePortalLinks.Where(row => row.CompanyId == company && row.BranchId == branch && row.RevokedAt == null
            && db.ClimateWarranties.Any(warranty => warranty.CompanyId == company && warranty.BranchId == branch
                && warranty.Id == row.WarrantyId && warranty.OrderId == order));
        var ids = await links.Select(row => row.Id).ToArrayAsync(ct);
        if (ids.Length == 0) return;
        var now = DateTimeOffset.UtcNow;
        await links.ExecuteUpdateAsync(set => set.SetProperty(row => row.RevokedAt, now).SetProperty(row => row.Version, row => row.Version + 1), ct);
        foreach (var id in ids) audit.Log(id, "clima.portal_revogar", detail: "Arquivamento da garantia ou da ordem de origem.");
    }

    private static void ValidateExpiry(DateOnly date)
    {
        if (date < Today || date.Year > 2100) throw new InvalidData("Informe uma validade de hoje em diante, até 2100.");
    }

    private async Task<ClimatePortalLink> FindLinkAsync(Guid id, CancellationToken ct) =>
        await Links.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static void CheckVersion(ClimatePortalLink row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
    }

    private static string NewSecret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    private static string Digest(string secret) => Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret)));
}

public sealed record ClimatePortalFile(byte[] Content, string Name);
