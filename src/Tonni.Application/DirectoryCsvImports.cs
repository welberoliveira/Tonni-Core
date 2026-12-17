using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record DirectoryImportKind(string Key, string Title);
public sealed record DirectoryImportNotice(int Line, string Reference, string Name, string Details, string Status, string? Error);
public sealed record DirectoryImportPreview(IReadOnlyList<DirectoryImportNotice> Rows, string? Token)
{
    public int Errors => Rows.Count(row => row.Error is not null);
    public int Created => Rows.Count(row => row.Status == DirectoryCsvImports.Create);
    public int Linked => Rows.Count(row => row.Status == DirectoryCsvImports.Link);
    public int Kept => Rows.Count(row => row.Status == DirectoryCsvImports.Keep);
}
public sealed record DirectoryImportResult(int Line, Guid Record, string Status);
public sealed record DirectoryImportReceipt(Guid Id, ushort Number, string Kind, string Author, DateTimeOffset Created,
    int CreatedCount, int LinkedCount, int KeptCount, IReadOnlyList<DirectoryImportResult>? Rows = null)
{
    public string Code => RecordCode.Format(Number, "IM");
}
public sealed record DirectoryImportHistory(IReadOnlyList<DirectoryImportReceipt> Items, bool HasNext);

public sealed class DirectoryCsvImports(TonniDb db, Access access, AccessService audit, Product product, RentalAssets assets,
    CompanyService companies, WorkshopSuppliers suppliers, IDataProtectionProvider protection)
{
    public const string RentalPath = "/ajustes/importacoes";
    public const string SecurityPath = "/clientes/importar";
    public const string Title = "Importações por CSV";
    public const string SecurityTitle = "Importar clientes";
    public string Path => PathFor(product.Slug);
    public bool AcceptsWorkbook => product.Slug == "seguranca";
    public string ScreenTitle => AcceptsWorkbook ? SecurityTitle : Title;
    public string FileTypes => AcceptsWorkbook ? "CSV ou XLSX" : "CSV";
    public string ModelName(string kind, string format) => $"modelo-{product.Slug}-{kind}.{format}";
    public const string Equipment = "equipamentos";
    public const string Clients = "clientes";
    public const string Suppliers = "fornecedores";
    public const string Create = "Cadastrar";
    public const string Link = "Vincular à filial";
    public const string Keep = "Manter cadastro";
    private const int MaximumRows = 200;
    private const int MaximumBytes = 1024 * 1024;
    private const int PageSize = 25;
    private static readonly DirectoryImportKind[] Kinds = [new(Equipment, "Equipamentos"), new(Clients, "Clientes"), new(Suppliers, "Fornecedores")];
    private readonly ITimeLimitedDataProtector _tokens = protection.CreateProtector(product.Slug == "seguranca"
        ? "Tonni.Seguranca.Importacao.Clientes.v1" : "Tonni.Locacao.Importacao.Csv.v1").ToTimeLimitedDataProtector();
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;

    private sealed record Candidate(int Line, string Reference, string Name, string Key, RentalAssetInput? Asset = null,
        ClientInput? Client = null, WorkshopSupplierInput? Supplier = null, string? Error = null);
    private sealed record Existing(Guid Id, int Version, bool Active, string Name, Guid? Local = null, int? LocalVersion = null);
    private sealed record PlanLine(Candidate Source, DirectoryImportNotice Notice, Existing? Match = null, Guid? Category = null, int? CategoryVersion = null);
    private sealed record Plan(Guid Id, Guid Company, Guid Branch, Guid Actor, string Kind, PlanLine[] Lines);
    private IQueryable<DirectoryImportBatch> History => db.DirectoryImportBatches.AsNoTracking().Where(row => row.CompanyId == Company
        && row.BranchId == Branch && (access.Unit.Administrator || row.AuthorId == access.User.Id));

    public static string PathFor(string segment) => segment switch
    {
        "locacao" => RentalPath,
        "seguranca" => SecurityPath,
        _ => throw new MissingRecord()
    };

    public static bool Available(string kind, AllowedUnit unit) => unit.Administrator && kind switch
    {
        Equipment => unit.Can(Permission.Operations),
        Clients => unit.Can(Permission.Clients),
        Suppliers => unit.Can(Permission.Operations) || unit.Can(Permission.Finance),
        _ => false
    };

    public IReadOnlyList<DirectoryImportKind> Options()
    {
        var visible = product.Slug switch
        {
            "locacao" => Kinds.Where(kind => Available(kind.Key, access.Unit)).ToArray(),
            "seguranca" => Kinds.Where(kind => kind.Key == Clients && access.Unit.Can(Permission.Clients)).ToArray(),
            _ => throw new MissingRecord()
        };
        return visible.Length != 0 ? visible : throw new AccessDenied();
    }

    public DirectoryImportKind Require(string? kind)
    {
        if (!Kinds.Any(item => item.Key == kind)) throw new InvalidData("Selecione o tipo de cadastro da importação.");
        return Options().SingleOrDefault(item => item.Key == kind) ?? throw new AccessDenied();
    }

    public string[] TemplateColumns(string kind)
    {
        Require(kind);
        var (required, optional) = Columns(kind);
        return [.. required, .. optional];
    }

    public byte[] Template(string kind) =>
        [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(string.Join(';', TemplateColumns(kind)) + "\r\n")];

    public async Task<DirectoryImportPreview> PreviewAsync(string kind, Upload upload, CancellationToken ct)
    {
        var selected = Require(kind);
        var source = await ReadFileAsync(kind, upload, ct);
        var lines = await ResolveAsync(source, ct);
        var plan = new Plan(Guid.NewGuid(), Company, Branch, access.User.Id, kind, lines);
        var token = lines.All(line => line.Notice.Error is null)
            ? _tokens.Protect(JsonSerializer.Serialize(plan), TimeSpan.FromMinutes(30)) : null;
        audit.Log(Branch, $"{product.Slug}.importacao_prever", detail: $"{selected.Title} · Linhas: {lines.Length}");
        await db.SaveChangesAsync(ct);
        return new(lines.Select(line => line.Notice).ToArray(), token);
    }

    public async Task<DirectoryImportReceipt> ConfirmAsync(string? token, CancellationToken ct)
    {
        Options();
        var plan = Open(token);
        Require(plan.Kind);
        if (plan.Company != Company || plan.Branch != Branch || plan.Actor != access.User.Id) throw new MissingRecord();
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (db.ProductSlug == "locacao" && plan.Kind == Clients
            && !await DbScope.LockOpenRentalCompanyAsync(db, Company, ct, exclusive: true))
            throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)
            || db.ProductSlug != "locacao" && plan.Kind == Clients && !await DbScope.LockCompanyAsync(db, Company, ct))
            throw new MissingRecord();
        var existing = await History.SingleOrDefaultAsync(row => row.Id == plan.Id, ct);
        if (existing is not null) return Receipt(existing, includeLines: true);
        var lines = await ResolveAsync(plan.Lines.Select(line => line.Source).ToArray(), ct);
        if (!lines.SequenceEqual(plan.Lines)) throw new ConcurrentEdit("Os cadastros mudaram desde a prévia. Confira o arquivo novamente.");
        var next = (await History.Select(row => (int?)row.Number).MaxAsync(ct) ?? 0) + 1;
        if (next > ushort.MaxValue) throw new InvalidData("A sequência de importações da filial atingiu o limite.");

        var results = new List<DirectoryImportResult>(lines.Length);
        foreach (var line in lines)
        {
            Guid id;
            if (line.Notice.Status == Keep) id = line.Match!.Local ?? line.Match.Id;
            else if (line.Source.Asset is { } asset) id = (await assets.SaveAsync(null, asset, null, ct)).Single();
            else if (line.Source.Client is { } customer) id = await companies.AddClientAsync(customer, ct, preserveExistingBranchDetails: true);
            else id = await suppliers.SaveAsync(null, line.Source.Supplier!, ct);
            results.Add(new(line.Source.Line, id, line.Notice.Status));
        }
        var batch = new DirectoryImportBatch
        {
            Id = plan.Id, CompanyId = Company, BranchId = Branch, AuthorId = access.User.Id, Number = (ushort)next,
            Author = access.User.Name[..Math.Min(access.User.Name.Length, 150)], Created = DateTimeOffset.UtcNow, Kind = plan.Kind,
            CreatedCount = results.Count(row => row.Status == Create), LinkedCount = results.Count(row => row.Status == Link),
            KeptCount = results.Count(row => row.Status == Keep), Results = JsonSerializer.Serialize(results)
        };
        db.DirectoryImportBatches.Add(batch);
        audit.Log(batch.Id, $"{product.Slug}.importacao_confirmar", detail: $"Novos: {batch.CreatedCount}. Vínculos: {batch.LinkedCount}. Mantidos: {batch.KeptCount}.");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return Receipt(batch, includeLines: true);
    }

    public async Task<DirectoryImportHistory> ListAsync(string? kind, int page, CancellationToken ct)
    {
        var visible = kind is null ? Options().Select(item => item.Key).ToArray() : new[] { Require(kind).Key };
        var rows = await History.Where(row => visible.Contains(row.Kind)).OrderByDescending(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        audit.Log(Branch, $"{product.Slug}.importacao_listar");
        await db.SaveChangesAsync(ct);
        return new(rows.Take(PageSize).Select(row => Receipt(row)).ToArray(), rows.Length > PageSize);
    }

    public async Task<DirectoryImportReceipt> ReadAsync(Guid id, CancellationToken ct)
    {
        var visible = Options().Select(item => item.Key).ToArray();
        var batch = await History.SingleOrDefaultAsync(row => row.Id == id && visible.Contains(row.Kind), ct) ?? throw new MissingRecord();
        audit.Log(id, $"{product.Slug}.importacao_consultar");
        await db.SaveChangesAsync(ct);
        return Receipt(batch, includeLines: true);
    }

    private static DirectoryImportReceipt Receipt(DirectoryImportBatch row, bool includeLines = false) => new(row.Id, row.Number, row.Kind, row.Author, row.Created,
        row.CreatedCount, row.LinkedCount, row.KeptCount, includeLines ? JsonSerializer.Deserialize<DirectoryImportResult[]>(row.Results) : null);

    private Plan Open(string? token)
    {
        const string invalid = "A prévia expirou ou é inválida. Envie o arquivo novamente.";
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2_500_000) throw new InvalidData(invalid);
        try { return JsonSerializer.Deserialize<Plan>(_tokens.Unprotect(token)) ?? throw new InvalidData(invalid); }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException) { throw new InvalidData(invalid); }
    }

    private async Task<PlanLine[]> ResolveAsync(Candidate[] source, CancellationToken ct)
    {
        var duplicates = source.Where(row => row.Error is null).GroupBy(row => row.Key).Where(group => group.Count() > 1)
            .Select(group => group.Key).ToHashSet();
        var lines = new List<PlanLine>(source.Length);
        foreach (var row in source)
        {
            var notice = new DirectoryImportNotice(row.Line, row.Reference, row.Name, Describe(row), Create, null);
            PlanLine Error(string message) => new(row, notice with { Status = "Corrigir", Error = message });
            if (row.Error is not null) { lines.Add(Error(row.Error)); continue; }
            if (duplicates.Contains(row.Key)) { lines.Add(Error("A identificação está repetida no arquivo.")); continue; }
            var matches = await ExistingAsync(row, ct);
            if (matches.Length > 1) { lines.Add(Error("Há mais de um cadastro com esta identificação. Confira a carteira.")); continue; }
            var match = matches.SingleOrDefault();
            if (match is { Active: false }) { lines.Add(Error("O cadastro está arquivado. Restaure-o pela ficha antes de importar.")); continue; }
            if (match is not null)
                notice = notice with { Name = match.Name, Status = row.Client is not null && match.Local is null ? Link : Keep };
            if (row.Asset is { } asset && match is null)
            {
                var category = await RentalAssetCategories.Within(db, Company, Branch).AsNoTracking().SingleOrDefaultAsync(item => item.Name == asset.Category, ct);
                lines.Add(category is { Active: false } ? Error("A categoria do equipamento está arquivada.")
                    : new(row, notice, match, category?.Id, category?.Version));
            }
            else lines.Add(new(row, notice, match));
        }
        return lines.ToArray();
    }

    private async Task<Existing[]> ExistingAsync(Candidate row, CancellationToken ct)
    {
        if (row.Asset is { } asset)
            return await db.Catalog.AsNoTracking().Where(item => item.CompanyId == Company && item.BranchId == Branch && item.Code == asset.Code)
                .Select(item => new Existing(item.Id, item.Version, item.Active, item.Name, null, null)).Take(2).ToArrayAsync(ct);
        if (row.Client is { } customer)
        {
            var accounts = db.Clients.AsNoTracking().Where(item => item.CompanyId == Company);
            accounts = customer.Document is null ? accounts.Where(item => item.TaxId == null && item.Name.ToLower() == customer.Name.ToLower())
                : accounts.Where(item => item.TaxId == customer.Document);
            var locals = db.ClientUnits.AsNoTracking().Where(item => item.CompanyId == Company && item.BranchId == Branch);
            return await (from client in accounts join unit in locals on client.Id equals unit.ClientId into units
                from unit in units.DefaultIfEmpty()
                select new Existing(client.Id, client.Version, unit == null || unit.Active, client.Name,
                    unit == null ? null : unit.Id, unit == null ? null : unit.Version)).Take(2).ToArrayAsync(ct);
        }
        var vendor = row.Supplier!;
        var filtered = db.WorkshopSuppliers.AsNoTracking().Where(item => item.CompanyId == Company && item.BranchId == Branch);
        filtered = vendor.TaxId is null ? filtered.Where(item => item.TaxId == null && item.Name.ToLower() == vendor.Name!.ToLower())
            : filtered.Where(item => item.TaxId == vendor.TaxId);
        return await filtered.Select(item => new Existing(item.Id, item.Version, item.Active, item.Name, null, null)).Take(2).ToArrayAsync(ct);
    }

    private async Task<Candidate[]> ReadFileAsync(string kind, Upload upload, CancellationToken ct)
    {
        var extension = System.IO.Path.GetExtension(upload.Name).ToLowerInvariant();
        var workbook = extension == ".xlsx" && AcceptsWorkbook;
        if (extension != ".csv" && !workbook) throw new InvalidData($"Selecione um arquivo {FileTypes}.");
        var (rows, _) = await ImportSheet.ReadAsync(upload, MaximumRows, MaximumBytes, ct);
        if (rows.Count < 2 || rows[0].Error is not null || rows[0].Cells.Values.Any(cell => cell.Formula))
            throw new InvalidData("Inclua o cabeçalho do modelo e ao menos uma linha de dados.");
        if (rows.Count > MaximumRows + 1) throw new InvalidData($"Separe o arquivo em lotes de até {MaximumRows} linhas de dados.");
        var (required, optional) = Columns(kind);
        var header = rows[0].Cells.ToDictionary(cell => cell.Key, cell => ImportSheet.Key(cell.Value.Value));
        var columns = header.Values.ToHashSet();
        if (columns.Count != header.Count || required.Any(name => !columns.Contains(ImportSheet.Key(name)))
            || columns.Except(required.Concat(optional).Select(ImportSheet.Key)).Any())
            throw new InvalidData("Confira os nomes das colunas no modelo deste cadastro.");
        var fields = header.ToDictionary(cell => cell.Value, cell => cell.Key);
        return rows.Skip(1).Select(row => ReadRow(kind, row, fields, workbook)).ToArray();
    }

    private static Candidate ReadRow(string kind, ImportSheet.Row row, Dictionary<string, int> header, bool workbook)
    {
        string Value(string name) => header.TryGetValue(name, out var index) ? row.Cells.GetValueOrDefault(index)?.Value.Trim() ?? "" : "";
        var name = Value("NOME");
        var reference = kind == Equipment ? Value("PATRIMONIO") : Value("DOCUMENTO");
        var extraColumns = workbook
            ? row.Cells.Any(cell => !header.ContainsValue(cell.Key) && !string.IsNullOrWhiteSpace(cell.Value.Value))
            : row.Cells.Count > header.Count;
        var error = row.Error;
        if (row.Cells.Values.Any(cell => cell.Formula)) error = "Use apenas valores, sem fórmulas, nas células de dados.";
        else if (extraColumns) error = "A linha contém dados em colunas sem cabeçalho.";
        if (error is not null) return new(row.Line, reference, name, "", Error: error);
        try
        {
            if (kind == Equipment)
            {
                var asset = RentalAssets.NormalizeDetails(new(reference, name, Value("CATEGORIA"), Value("OBSERVACOES"), 1));
                return new(row.Line, asset.Code, asset.Name, ImportSheet.Key(asset.Code), Asset: asset);
            }
            if (kind == Clients)
            {
                var client = new ClientInput(CompanyService.Text(name, "Nome", 150), CompanyService.TaxId(reference),
                    CompanyService.Text(Value("ENDERECO"), "Endereço", 250), CompanyService.Text(Value("CONTATO"), "Contato", 150, false),
                    CompanyService.Email(Value("E-MAIL"), false));
                return new(row.Line, client.Document ?? "", client.Name, Identity(client.Document, client.Name), Client: client);
            }
            var supplier = WorkshopSuppliers.NormalizeDetails(new(name, reference, Value("CATEGORIA"), Value("TELEFONE"), Value("WHATSAPP"),
                Value("E-MAIL"), Value("CIDADE"), Value("ENDERECO"), Value("OBSERVACOES")));
            return new(row.Line, supplier.TaxId ?? "", supplier.Name!, Identity(supplier.TaxId, supplier.Name!), Supplier: supplier);
        }
        catch (InvalidData failure) { return new(row.Line, reference, name, "", Error: failure.Message); }
    }

    private static string Identity(string? document, string name) => document is null ? "nome:" + ImportSheet.Key(name) : "documento:" + document;

    private static string Describe(Candidate row)
    {
        string?[] values = row.Asset is { } asset ? [asset.Category, asset.Notes]
            : row.Client is { } client ? [client.Address, client.Contact, client.Email]
            : row.Supplier is { } vendor ? [vendor.Category, vendor.Phone, vendor.WhatsApp, vendor.Email, vendor.City, vendor.Address, vendor.Note] : [];
        return string.Join(" · ", values.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static (string[] Required, string[] Optional) Columns(string kind) => kind switch
    {
        Equipment => (["Patrimônio", "Nome", "Categoria"], ["Observações"]),
        Clients => (["Nome", "Endereço"], ["Documento", "Contato", "E-mail"]),
        Suppliers => (["Nome"], ["Documento", "Categoria", "Telefone", "WhatsApp", "E-mail", "Cidade", "Endereço", "Observações"]),
        _ => throw new MissingRecord()
    };
}
