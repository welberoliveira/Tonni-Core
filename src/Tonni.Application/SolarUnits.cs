using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarPage<T>(IReadOnlyList<T> Rows, bool More);
public sealed record SolarFileInput(string Name, byte[] Content);
public sealed record SolarFile(string Name, string Media, byte[] Content);
public sealed record SolarUnitInput(Guid Operation, Guid Client, string? Code, string? Name, string? Distributor, string? Site,
    string? City, string? State, string? ConsumerClass, int Version = 0);
public sealed class SolarUnitView
{
    public Guid Id { get; init; }
    public Guid? ClientId { get; init; }
    public string? Client { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string Distributor { get; init; } = "";
    public string? Site { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? ConsumerClass { get; init; }
    public bool Active { get; init; }
    public int Version { get; init; }
    public string? BillName { get; init; }
}
public sealed record SolarUnitOption(Guid Id, Guid Client, string Label);

public sealed partial class SolarSales(TonniDb db, Access access, AccessService audit, Product product, WorkService work, CompanyService company,
    FileVerification verification)
{
    public const int PageSize = 25;
    public const int FileLimit = 3 * 1024 * 1024;
    public bool Finance => access.Unit.Can(Permission.Finance);
    public bool Administrator => access.Unit.Administrator;
    private static DateOnly Today => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).Date);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private Guid Actor => access.User.Id;

    public void Require(bool financial = false)
    {
        if (product.Slug != "energia-solar") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (financial) access.Require(Permission.Finance);
    }

    private IQueryable<T> Local<T>(IQueryable<T> records) where T : class, IBranchRecord =>
        records.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    private async Task LockAsync(CancellationToken ct, bool financial = false)
    {
        Require(financial);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    private IQueryable<SolarUnitView> Units()
    {
        var bills = Local(db.SolarReferenceBills).AsNoTracking().Where(row => row.PremiseId == null);
        var finance = Finance;
        return from item in Local(db.Catalog).AsNoTracking()
               join linked in Local(db.SolarConsumers).AsNoTracking() on item.Id equals linked.Id into consumers
               from linked in consumers.DefaultIfEmpty()
               join unit in Local(db.ClientUnits).AsNoTracking() on linked.ClientUnitId equals unit.Id into members
               from unit in members.DefaultIfEmpty()
               join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id into customers
               from client in customers.DefaultIfEmpty()
               select new SolarUnitView
               {
                   Id = item.Id, Code = item.Code, Name = item.Name, Distributor = item.Detail, Active = item.Active, Version = item.Version,
                   ClientId = linked == null ? null : (Guid?)linked.ClientUnitId, Client = client == null ? null : client.Name,
                   Site = linked == null ? null : linked.Site, City = linked == null ? null : linked.City,
                   State = linked == null ? null : linked.State, ConsumerClass = linked == null ? null : linked.ConsumerClass,
                   BillName = finance ? bills.Where(row => row.UnitId == item.Id).OrderByDescending(row => row.Uploaded).ThenByDescending(row => row.Id)
                       .Select(row => row.Name).FirstOrDefault() : null
               };
    }

    public async Task<SolarPage<SolarUnitView>> ListUnitsAsync(string? search, Guid? client, bool inactive, int page, CancellationToken ct)
    {
        Require();
        var rows = Units().Where(row => row.Active != inactive);
        var term = CompanyService.Text(search, "Busca", 150, required: false);
        if (term.Length != 0)
            rows = rows.Where(row => row.Name.Contains(term) || row.Code.Contains(term) || row.Distributor.Contains(term)
                || row.Client != null && row.Client.Contains(term) || row.City != null && row.City.Contains(term));
        if (client.HasValue) rows = rows.Where(row => row.ClientId == client);
        return await PageAsync(rows.OrderBy(row => row.Code).ThenBy(row => row.Id), page, ct);
    }

    public async Task<SolarUnitView> ReadUnitAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Units().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<IReadOnlyList<SolarUnitOption>> UnitOptionsAsync(CancellationToken ct)
    {
        Require();
        return await (from consumer in Local(db.SolarConsumers).AsNoTracking()
                      join item in Local(db.Catalog).AsNoTracking() on consumer.Id equals item.Id
                      join link in Local(db.ClientUnits).AsNoTracking() on consumer.ClientUnitId equals link.Id
                      join client in db.Clients.AsNoTracking() on link.ClientId equals client.Id
                      where item.Active && link.Active
                      orderby client.Name, item.Code
                      select new SolarUnitOption(consumer.Id, link.Id, client.Name + " · " + item.Code + " · " + item.Name)).ToListAsync(ct);
    }

    public Task<IReadOnlyList<ClientOption>> ClientsAsync(CancellationToken ct)
    {
        Require();
        return company.OperationClientsAsync(ct);
    }

    public async Task<Guid> SaveUnitAsync(Guid? id, SolarUnitInput input, SolarFileInput? file, CancellationToken ct)
    {
        await LockAsync(ct);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Informe um identificador da operação.");
        var item = await Local(db.Catalog).SingleOrDefaultAsync(row => row.Id == key, ct);
        var link = await Local(db.SolarConsumers).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && item is null) throw new MissingRecord();
        if (item is { Active: false }) throw new InvalidData("Restaure a unidade antes de editar.");
        var code = item?.Code ?? CompanyService.Text(input.Code, "Identificador da unidade", 150).ToUpperInvariant();
        var name = CompanyService.Text(input.Name, "Nome da unidade", 150);
        var distributor = CompanyService.Text(input.Distributor, "Distribuidora", 150);
        var site = CompanyService.Text(input.Site, "Local de instalação", 300);
        var city = CompanyService.Text(input.City, "Cidade", 100);
        var state = CompanyService.Text(input.State, "UF", 2, false).ToUpperInvariant();
        if (state.Length > 0 && !BrazilianStates.Contains(state, StringComparer.Ordinal))
            throw new InvalidData("Selecione uma UF válida.");
        var classification = CompanyService.Text(input.ConsumerClass, "Classe de consumo", 50, false);
        if (item is not null && !id.HasValue)
        {
            if (link is not null && item.Version == 1 && item.Code == input.Code?.Trim().ToUpperInvariant()
                && (item.Name, item.Detail, link.ClientUnitId, link.Site, link.City, link.State, link.ConsumerClass) ==
                   (name, distributor, input.Client, site, city, state, classification)
                && await SameUnitFileAsync(key, file, ct)) return key;
            throw new ConcurrentEdit("O identificador do cadastro já está em uso.");
        }
        if (item is not null && item.Version != input.Version) throw new ConcurrentEdit();
        if (item is not null && id.HasValue && input.Code is not null && !string.Equals(code, input.Code.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Mantenha o identificador original da unidade consumidora.");
        if (link is not null && link.ClientUnitId != input.Client)
            throw new InvalidData("Mantenha o cliente desta unidade consumidora. Cadastre outra unidade para uma titularidade diferente.");
        if (!await DbScope.ActiveClientAsync(db, Company, Branch, input.Client, ct))
            throw new InvalidData("Selecione um cliente ativo nesta filial.");
        if (await Local(db.Catalog).AnyAsync(row => row.Id != key && row.Code == code, ct))
            throw new ConcurrentEdit("Já existe uma unidade com esse identificador nesta filial.");
        var bill = await VerifyBillAsync(file, key, null, ct);
        if (item is null)
        {
            item = new() { Id = key, CompanyId = Company, BranchId = Branch, Code = code };
            db.Catalog.Add(item);
        }
        else item.Version++;
        if (link is null)
        {
            link = new() { Id = key, CompanyId = Company, BranchId = Branch, ClientUnitId = input.Client };
            db.SolarConsumers.Add(link);
        }
        item.Name = name;
        item.Detail = distributor;
        link.Site = site;
        link.City = city;
        link.State = state;
        link.ConsumerClass = classification;
        if (bill is not null) db.SolarReferenceBills.Add(bill);
        audit.Log(key, id.HasValue ? "solar.unidade_editar" : "solar.unidade_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetUnitActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Local(db.Catalog).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Version++;
        row.Active = active;
        audit.Log(id, active ? "solar.unidade_restaurar" : "solar.unidade_arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<SolarFile> DownloadBillAsync(Guid unit, Guid? premise, CancellationToken ct)
    {
        Require(financial: true);
        var bill = await Local(db.SolarReferenceBills).AsNoTracking().Where(row => row.UnitId == unit && row.PremiseId == premise)
            .OrderByDescending(row => row.Uploaded).ThenByDescending(row => row.Id).FirstOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(premise ?? unit, "solar.conta_baixar");
        await db.SaveChangesAsync(ct);
        return new(bill.Name, bill.MediaType, bill.Content);
    }

    private async Task<bool> SameUnitFileAsync(Guid unit, SolarFileInput? received, CancellationToken ct)
    {
        if (received is not null && !Finance) throw new AccessDenied();
        if (!Finance) return true;
        var found = await Local(db.SolarReferenceBills).AsNoTracking().Where(row => row.UnitId == unit && row.PremiseId == null)
            .OrderByDescending(row => row.Uploaded).FirstOrDefaultAsync(ct);
        return received is null ? found is null : found is not null
            && found.Name == received.Name && found.Content.AsSpan().SequenceEqual(received.Content);
    }

    private async Task<SolarReferenceBill?> VerifyBillAsync(SolarFileInput? input, Guid unit, Guid? premise, CancellationToken ct)
    {
        if (input is null) return null;
        Require(financial: true);
        var name = CompanyService.Text(input.Name, "Nome do arquivo", 160);
        if (input.Content.Length is 0 or > FileLimit || name.Any(ch => char.IsControl(ch) || ch is '/' or '\\'))
            throw new InvalidData("Use um arquivo de até 3 MB com nome válido.");
        var media = FileVerification.MediaType(name, input.Content);
        if (media is not ("application/pdf" or "image/png" or "image/jpeg" or "image/webp"))
            throw new InvalidData("A conta de referência deve ser PDF ou imagem PNG, JPEG ou WebP.");
        try
        {
            if (!await verification.CleanAsync(input.Content, ct)) throw new InvalidData("A verificação de segurança não liberou o arquivo.");
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is IOException or System.Net.Sockets.SocketException or OperationCanceledException)
        { throw new InvalidData("A verificação de arquivos está indisponível. Repita o envio."); }
        return new() { CompanyId = Company, BranchId = Branch, UnitId = unit, PremiseId = premise,
            Name = name, MediaType = media, Content = input.Content, Uploaded = DateTimeOffset.UtcNow };
    }

    public static IReadOnlyList<string> BrazilianStates => Tonni.Modules.BrazilianStates.Codes;

    private async Task<SolarUnitView> ActiveUnitAsync(Guid id, CancellationToken ct)
    {
        var unit = await ReadUnitAsync(id, ct);
        if (!unit.Active || unit.ClientId is not Guid client || !await Local(db.ClientUnits).AnyAsync(row => row.Id == client && row.Active, ct))
            throw new InvalidData("Selecione uma unidade ativa vinculada a um cliente da filial.");
        return unit;
    }

    private static async Task<SolarPage<T>> PageAsync<T>(IQueryable<T> query, int page, CancellationToken ct)
    {
        var rows = await query.Skip((Math.Clamp(page, 1, 2000) - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        return new(rows.Take(PageSize).ToArray(), rows.Count > PageSize);
    }

    private static string Hash<T>(T input) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
    private static DateOnly Date(DateOnly? input, string label) => input is { Year: >= 2000 and <= 2100 } date ? date
        : throw new InvalidData($"Informe {label} válido.");
    private static decimal Number(decimal? input, decimal min, decimal max, int precision, string label) =>
        input is decimal value && value >= min && value <= max && value == decimal.Round(value, precision) ? value
            : throw new InvalidData($"Informe {label} entre {min.ToString(CultureInfo.CurrentCulture)} e {max.ToString(CultureInfo.CurrentCulture)}, com até {precision} casas decimais.");
}
