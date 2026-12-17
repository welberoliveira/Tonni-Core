using System.Data;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopCertificateSource
{
    public Guid Id { get; init; }
    public Guid Order { get; init; }
    public Guid ClientUnit { get; init; }
    public ushort OrderNumber { get; init; }
    public string Client { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Label { get; init; } = "";
    public DateTimeOffset Issued { get; init; }
    public bool Available { get; init; }
    public string OrderCode => RecordCode.Format(OrderNumber, RecordCode.OrderPrefix);
}

public sealed record WorkshopCertificateInput(Guid Document, DateOnly ExpiresOn, string? Observation, int Version = 0);
public sealed record WorkshopCertificateRow
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public WorkshopCertificateSource Source { get; init; } = null!;
    public DateOnly ExpiresOn { get; init; }
    public string Observation { get; init; } = "";
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset? RevokedAt { get; init; }
    public long AccessCount { get; init; }
    public int Version { get; init; }
    public string Code => RecordCode.Format(Number, WorkshopCertificateLinks.Prefix);
    public string Status => RevokedAt.HasValue ? WorkshopCertificateLinks.Revoked : ExpiresOn < WorkshopCertificateLinks.Today
        ? WorkshopCertificateLinks.Expired : Source.Available ? WorkshopCertificateLinks.Active : WorkshopCertificateLinks.Unavailable;
}

public sealed record WorkshopCertificateList(IReadOnlyList<WorkshopCertificateRow> Rows, bool HasNext);
public sealed record WorkshopCertificatePublic(string Code, string Label, string OrderCode, string Client, DateTimeOffset Issued, DateOnly ExpiresOn);
public sealed record WorkshopCertificateFile(byte[] Content, string Name);

public sealed partial class WorkshopCertificateLinks(TonniDb db, Access access, AccessService audit, Product product,
    IDataProtectionProvider protection, WorkshopCertificateWhatsApp? whatsapp = null)
{
    public const string Title = "Certificados e comprovantes do cliente";
    public const string Path = "/certificados-cliente";
    public const string PublicPath = "/consultar-certificado";
    public const string Prefix = "CE";
    public const string Active = "Ativo";
    public const string Revoked = "Revogado";
    public const string Expired = "Expirado";
    public const string Unavailable = "Indisponível";
    private const int PageSize = 25;
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, SaoPaulo).DateTime);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations);
    public static bool Supports(string kind) => kind is "certificado-manutencao" or "comprovante-entrega";
    public static string PublicAddress(string origin, Product product, string code) => $"{origin}{product.Prefix}{PublicPath}#acesso={code}";

    private IQueryable<WorkshopCertificateLink> Links => db.WorkshopCertificateLinks.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private IQueryable<WorkshopCertificateSource> Sources(Guid company, Guid branch, bool anonymous = false)
    {
        var documents = anonymous ? db.IssuedStageDocuments.IgnoreQueryFilters() : db.IssuedStageDocuments;
        var orders = anonymous ? db.Orders.IgnoreQueryFilters() : db.Orders;
        var units = anonymous ? db.ClientUnits.IgnoreQueryFilters() : db.ClientUnits;
        var clients = anonymous ? db.Clients.IgnoreQueryFilters() : db.Clients;
        return from document in documents.AsNoTracking()
               join order in orders.AsNoTracking() on new { document.CompanyId, document.BranchId, Id = document.OrderId }
                   equals new { order.CompanyId, order.BranchId, order.Id }
               join unit in units.AsNoTracking() on new { order.CompanyId, order.BranchId, Id = order.ClientUnitId }
                   equals new { unit.CompanyId, unit.BranchId, unit.Id }
               join client in clients.AsNoTracking() on new { unit.CompanyId, Id = unit.ClientId } equals new { client.CompanyId, client.Id }
               where document.CompanyId == company && document.BranchId == branch
                   && (document.Kind == "certificado-manutencao" || document.Kind == "comprovante-entrega")
               select new WorkshopCertificateSource { Id = document.Id, Order = document.OrderId, OrderNumber = order.SequenceNumber, ClientUnit = unit.Id,
                   Client = client.Name, Kind = document.Kind, Label = document.Name, Issued = document.Issued, Available = unit.Active && !order.Archived };
    }

    private IQueryable<WorkshopCertificateRow> Rows => from link in Links.AsNoTracking()
        join source in Sources(Company, Branch) on link.DocumentId equals source.Id
        select new WorkshopCertificateRow { Id = link.Id, Number = link.Number, Source = source, ExpiresOn = link.ExpiresOn,
            Observation = link.Observation, Created = link.Created, RevokedAt = link.RevokedAt, AccessCount = link.AccessCount, Version = link.Version };

    public async Task<WorkshopCertificateList> ListAsync(string? search, string? status, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var today = Today;
        var rows = Rows;
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            var order = RecordCode.Parse(term, RecordCode.OrderPrefix);
            rows = rows.Where(row => row.Number == number || row.Source.OrderNumber == order || row.Source.Client.Contains(term) || row.Source.Label.Contains(term));
        }
        rows = status switch
        {
            Active => rows.Where(row => row.RevokedAt == null && row.ExpiresOn >= today && row.Source.Available),
            Revoked => rows.Where(row => row.RevokedAt != null),
            Expired => rows.Where(row => row.RevokedAt == null && row.ExpiresOn < today),
            Unavailable => rows.Where(row => row.RevokedAt == null && row.ExpiresOn >= today && !row.Source.Available),
            _ => rows
        };
        var result = await rows.OrderByDescending(row => row.Number).Skip((Math.Clamp(page, 1, 3000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(result.Take(PageSize).ToArray(), result.Length > PageSize);
    }

    public async Task<IReadOnlyList<WorkshopCertificateSource>> ChoicesAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        var sources = Sources(Company, Branch).Where(row => row.Available && !Links.Any(link => link.DocumentId == row.Id));
        var choices = (await sources.OrderByDescending(row => row.Issued).ThenBy(row => row.Id).Take(100).ToArrayAsync(ct)).ToList();
        if (selected is Guid id && !choices.Any(row => row.Id == id) && await sources.SingleOrDefaultAsync(row => row.Id == id, ct) is { } found)
            choices.Add(found);
        return choices;
    }

    public async Task<Guid?> ForDocumentAsync(Guid document, CancellationToken ct)
    {
        Require();
        return await Links.Where(row => row.DocumentId == document).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
    }

    public async Task<WorkshopCertificateRow> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopCertificateInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        CheckExpiry(input.ExpiresOn);
        var observation = CompanyService.Text(input.Observation, "Observações internas", 400, false);
        var source = await FindSourceAsync(input.Document, ct);
        if (id is Guid key)
        {
            var current = await FindAsync(key, input.Version, ct);
            if (current.DocumentId != input.Document) throw new InvalidData("A emissão original do link não pode ser alterada.");
            if (current.ExpiresOn < Today || current.RevokedAt.HasValue) RenewKey(current);
            else if (current.ExpiresOn == input.ExpiresOn && current.Observation == observation) return key;
            current.ExpiresOn = input.ExpiresOn;
            current.Observation = observation;
            current.Version++;
            audit.Log(key, "oficina.certificado_link_editar");
            await db.SaveChangesAsync(ct);
            return key;
        }
        if (input.Version != 0) throw new ConcurrentEdit();
        var existing = await Links.AsNoTracking().SingleOrDefaultAsync(row => row.DocumentId == source.Id, ct);
        if (existing is not null)
        {
            if (existing.ExpiresOn == input.ExpiresOn && existing.Observation == observation && existing.RevokedAt == null) return existing.Id;
            throw new ConcurrentEdit("Já existe um link para esta emissão. Abra o vínculo na carteira para editá-lo.");
        }
        var number = await Links.MaxAsync(row => (ushort?)row.Number, ct);
        if (number == ushort.MaxValue) throw new InvalidData("A sequência de links desta filial atingiu o limite.");
        var link = new WorkshopCertificateLink { CompanyId = Company, BranchId = Branch, OrderId = source.Order, DocumentId = source.Id,
            AuthorId = access.User.Id, Number = (ushort)(number.GetValueOrDefault() + 1), ExpiresOn = input.ExpiresOn,
            Observation = observation, Created = DateTimeOffset.UtcNow };
        RenewKey(link);
        db.WorkshopCertificateLinks.Add(link);
        audit.Log(link.Id, "oficina.certificado_link_criar");
        await db.SaveChangesAsync(ct);
        return link.Id;
    }

    public async Task SetRevokedAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindAsync(id, version, ct);
        if (row.RevokedAt.HasValue) return;
        row.RevokedAt = DateTimeOffset.UtcNow;
        row.Version++;
        audit.Log(id, "oficina.certificado_link_revogar");
        await db.SaveChangesAsync(ct);
    }

    public async Task RotateAsync(Guid id, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindAsync(id, version, ct);
        if (row.RevokedAt.HasValue || row.ExpiresOn < Today) throw new InvalidData("Edite a validade para gerar um novo acesso.");
        await FindSourceAsync(row.DocumentId, ct);
        RenewKey(row);
        row.Version++;
        audit.Log(id, "oficina.certificado_link_rotacionar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<string> AddressCodeAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Links.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (row.RevokedAt.HasValue || row.ExpiresOn < Today) throw new MissingRecord();
        await FindSourceAsync(row.DocumentId, ct);
        var secret = Protector(row).Unprotect(row.ProtectedSecret);
        audit.Log(row.Id, "oficina.certificado_link_exibir");
        await db.SaveChangesAsync(ct);
        return secret;
    }

    public Task<WorkshopCertificatePublic> OpenAsync(string? code, CancellationToken ct) => WithPublicLinkAsync(code, true,
        (_, row, source, _) => Task.FromResult(new WorkshopCertificatePublic(RecordCode.Format(row.Number, Prefix), source.Label,
            source.OrderCode, source.Client, source.Issued, row.ExpiresOn)), ct);

    public Task<WorkshopCertificateFile> DownloadAsync(string? code, CancellationToken ct) => WithPublicLinkAsync(code, false,
        async (documents, _, source, token) => new WorkshopCertificateFile(await documents.Select(row => row.Content).SingleAsync(token),
            $"{source.OrderCode}-{source.Kind}.pdf"), ct);

    private async Task<T> WithPublicLinkAsync<T>(string? code, bool opens,
        Func<IQueryable<IssuedStageDocument>, WorkshopCertificateLink, WorkshopCertificateSource, CancellationToken, Task<T>> read, CancellationToken ct)
    {
        EnsureProduct();
        if (code is not { Length: 64 } || !code.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f')) throw new MissingRecord();
        var hash = AccessService.Hash(code);
        var today = Today;
        var candidates = db.WorkshopCertificateLinks.IgnoreQueryFilters().AsNoTracking().Where(row => row.SecretHash == hash
            && row.RevokedAt == null && row.ExpiresOn >= today);
        var scope = await candidates.Select(row => new { row.Id, row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, scope.CompanyId, scope.BranchId, ct, shared: true)) throw new MissingRecord();
        var link = await candidates.SingleOrDefaultAsync(row => row.Id == scope.Id && row.CompanyId == scope.CompanyId && row.BranchId == scope.BranchId, ct)
            ?? throw new MissingRecord();
        var source = await Sources(link.CompanyId, link.BranchId, anonymous: true)
            .SingleOrDefaultAsync(row => row.Id == link.DocumentId && row.Order == link.OrderId && row.Available, ct) ?? throw new MissingRecord();
        var document = db.IssuedStageDocuments.IgnoreQueryFilters().AsNoTracking().Where(row => row.Id == source.Id && row.OrderId == link.OrderId
            && row.CompanyId == link.CompanyId && row.BranchId == link.BranchId);
        var result = await read(document, link, source, ct);
        if (opens)
            await candidates.Where(row => row.Id == link.Id).ExecuteUpdateAsync(update => update.SetProperty(row => row.AccessCount, row => row.AccessCount + 1), ct);
        db.Audit.Add(new Audit { CompanyId = link.CompanyId, BranchId = link.BranchId, EntityId = link.Id,
            Action = opens ? "oficina.certificado_link_acessar" : "oficina.certificado_link_baixar", Result = "permitido", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return result;
    }

    private async Task<WorkshopCertificateSource> FindSourceAsync(Guid id, CancellationToken ct) =>
        await Sources(Company, Branch).SingleOrDefaultAsync(row => row.Id == id && row.Available, ct)
        ?? throw new InvalidData("Selecione uma emissão de certificado ou comprovante de uma ordem ativa na filial.");

    private async Task<WorkshopCertificateLink> FindAsync(Guid id, int version, CancellationToken ct)
    {
        var row = await Links.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        return row;
    }

    private void Require()
    {
        EnsureProduct();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    private void EnsureProduct()
    {
        if (product.Slug != "extintores") throw new MissingRecord();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private static void CheckExpiry(DateOnly day)
    {
        if (day < Today || day.Year > 2100) throw new InvalidData("Informe uma validade de hoje em diante, até 2100.");
    }

    private IDataProtector Protector(WorkshopCertificateLink row) =>
        protection.CreateProtector("Tonni.Extintores.Certificado.Link.v1").CreateProtector($"{row.CompanyId:D}/{row.BranchId:D}/{row.Id:D}");

    private void RenewKey(WorkshopCertificateLink row)
    {
        var secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        row.SecretHash = AccessService.Hash(secret);
        row.ProtectedSecret = Protector(row).Protect(secret);
        row.RevokedAt = null;
    }
}
