using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateImportContext(Guid? Client = null, Guid? Place = null, Guid? Room = null);
public sealed record ClimateImportReviewLine(int Line, string Client, string Place, string Room, string Model, string Code, string Action, string? Error);
public sealed record ClimateImportPreview(ClimateImportReviewLine[] Lines, ClimateImportLine[] Fields, string ReviewText, string? Extracted, string? Token)
{
    public int Errors => Lines.Count(line => line.Error is not null);
}
public sealed record ClimateImportResultRow(int Line, Guid Client, Guid? Place, Guid? Room, Guid? Model, Guid? Equipment, string Action);
public sealed record ClimateImportReceipt(Guid Id, ushort Number, string Kind, string Origin, string Author, DateTimeOffset Created,
    int Lines, int CreatedRecords, int LinkedRecords, ClimateImportResultRow[]? Results = null)
{
    public string Code => RecordCode.Format(Number, "IM");
}

public sealed partial class ClimateAssetImports(TonniDb db, ClimateAssets assets, CompanyService companies, Access access, AccessService audit,
    IDataProtectionProvider protection, ClimateMediaReader media)
{
    public const string Text = "Texto";
    public const string Sheet = "Planilha";
    public const string Photo = "Foto";
    public const string Audio = "Áudio";
    public const string Pdf = "PDF";
    public const string Path = "/importacao";
    public const string Title = "Cadastro assistido e importação";
    public const string Create = "Cadastrar";
    public const string Link = "Vincular";
    public const string Keep = "Reutilizar";
    public static IReadOnlyList<string> Kinds { get; } = [Text, Sheet, Photo, Audio, Pdf];
    private const int PageSize = 25;
    private readonly ITimeLimitedDataProtector tokens = protection.CreateProtector("Tonni.Climatizacao.ImportacaoAtivos.v1").ToTimeLimitedDataProtector();
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<T> Local<T>(DbSet<T> table) where T : class, IBranchRecord => table.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<ClimateAssetImport> Visible => Local(db.ClimateAssetImports).Where(row => access.Unit.Administrator || row.ActorId == access.User.Id);
    public bool MediaReady(string type) => media.Available(type);
    public static byte[] Template() => ClimateImportSource.Template();
    public static IReadOnlyList<string> Labels => ClimateImportSource.Headers;
    public static string?[] Values(ClimateImportLine row) => ClimateImportSource.Values(row);

    private sealed record ImportTicket(Guid Id, Guid Company, Guid Branch, Guid Actor, ClimateImportContext Context, string Kind,
        string Origin, ClimateImportLine[] Lines, string Snapshot);
    private sealed record Reference(string Key, Guid? Id, int Version, string Label, string Action, ClimateInput? Input = null, ClientInput? Customer = null);
    private sealed record Planned(int Line, Reference? Client, Reference? Place, Reference? Room, Reference? Model, Reference? Equipment, string? Error);

    public async Task<ClimateImportPreview> PreviewAsync(ClimateImportContext context, string? kind, string? origin, string? text, Upload? file,
        bool revision, CancellationToken ct)
    {
        assets.Require(manage: true);
        if (kind is null || !Kinds.Contains(kind)) throw new InvalidData("Escolha o tipo de entrada.");
        origin = CompanyService.Text(origin, "Origem do cadastro", 150, false);
        string? extracted = null;
        ClimateImportLine[] lines;
        if (revision || kind == Text)
            lines = ClimateImportSource.Text(text ?? "", revision);
        else
        {
            if (file is null) throw new InvalidData("Selecione um arquivo coerente com o tipo de entrada.");
            if (kind == Sheet) lines = await ClimateImportSource.SheetAsync(file, ct);
            else
            {
                extracted = await media.ReadAsync(kind, file, ct);
                lines = ClimateImportSource.Text(extracted, false);
            }
        }
        return await BuildPreviewAsync(context, kind, origin, lines, extracted, ct);
    }

    public Task<ClimateImportPreview> PreviewFieldsAsync(ClimateImportContext context, string? kind, string? origin, string?[] fields,
        int[] lineNumbers, CancellationToken ct)
    {
        assets.Require(manage: true);
        if (kind is null || !Kinds.Contains(kind)) throw new InvalidData("Escolha o tipo de entrada.");
        origin = CompanyService.Text(origin, "Origem do cadastro", 150, false);
        return BuildPreviewAsync(context, kind, origin, ClimateImportSource.FromFields(fields, lineNumbers), null, ct);
    }

    private async Task<ClimateImportPreview> BuildPreviewAsync(ClimateImportContext context, string kind, string origin, ClimateImportLine[] lines,
        string? extracted, CancellationToken ct)
    {
        var planned = await PlanAsync(context, lines, ct);
        var ticket = new ImportTicket(Guid.NewGuid(), Company, Branch, access.User.Id, context, kind, origin, lines, Fingerprint(planned));
        var token = planned.All(row => row.Error is null) ? tokens.Protect(JsonSerializer.Serialize(ticket), TimeSpan.FromMinutes(30)) : null;
        audit.Log(Branch, "clima.importacao_prever", detail: $"Linhas: {lines.Length}.");
        await db.SaveChangesAsync(ct);
        var projected = planned.Select((row, index) =>
        {
            var source = lines[index];
            return new ClimateImportReviewLine(row.Line, row.Client?.Label ?? source.Client ?? "", row.Place?.Label ?? source.Place ?? "",
                row.Room?.Label ?? source.Room ?? "", row.Model?.Label ?? source.Model ?? "", row.Equipment?.Label ?? source.Code ?? "",
                row.Error is not null ? "Revisar" : Describe(row), row.Error);
        }).ToArray();
        return new(projected, lines, ClimateImportSource.Csv(lines), extracted, token);
    }

    public async Task<ClimateImportReceipt> ConfirmAsync(string? token, CancellationToken ct)
    {
        assets.Require(manage: true);
        var ticket = Open(token);
        if (ticket.Company != Company || ticket.Branch != Branch || ticket.Actor != access.User.Id) throw new MissingRecord();
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        var previous = await Visible.AsNoTracking().SingleOrDefaultAsync(record => record.Id == ticket.Id, ct);
        if (previous is not null) return Receipt(previous, true);
        var planned = await PlanAsync(ticket.Context, ticket.Lines, ct);
        if (planned.Any(row => row.Error is not null) || Fingerprint(planned) != ticket.Snapshot)
            throw new ConcurrentEdit("Os cadastros mudaram desde a prévia. Gere uma nova conferência.");
        var next = (await Local(db.ClimateAssetImports).Select(row => (int?)row.Number).MaxAsync(ct) ?? 0) + 1;
        if (next > ushort.MaxValue) throw new InvalidData("A sequência de importações da filial atingiu o limite.");
        var results = new List<ClimateImportResultRow>();
        var saved = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var created = 0;
        var linked = 0;
        foreach (var line in planned)
        {
            var client = (await Resolve(line.Client, "clientes", null, null))!.Value;
            var place = await Resolve(line.Place, "locais", client, null);
            var room = await Resolve(line.Room, "ambientes", place, null);
            var model = await Resolve(line.Model, "modelos-equipamentos", null, null);
            var equipment = await Resolve(line.Equipment, "equipamentos", room, model);
            results.Add(new(line.Line, client, place, room, model, equipment, Describe(line)));
        }
        var confirmed = DateTimeOffset.UtcNow;
        confirmed = confirmed.AddTicks(-(confirmed.Ticks % TimeSpan.TicksPerMicrosecond));
        var record = new ClimateAssetImport { Id = ticket.Id, CompanyId = Company, BranchId = Branch, ActorId = access.User.Id,
            Number = (ushort)next, Kind = ticket.Kind, Origin = ticket.Origin, Author = access.User.Name[..Math.Min(access.User.Name.Length, 150)],
            Created = confirmed, Lines = results.Count, CreatedRecords = created, LinkedRecords = linked, Result = JsonSerializer.Serialize(results) };
        db.ClimateAssetImports.Add(record);
        audit.Log(record.Id, "clima.importacao_confirmar", detail: $"Linhas: {results.Count}. Cadastros: {created}. Vínculos: {linked}.");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Receipt(record, true);

        async Task<Guid?> Resolve(Reference? node, string resource, Guid? parent, Guid? model)
        {
            if (node is null) return null;
            if (node.Action == Keep) return node.Id;
            if (saved.TryGetValue(node.Key, out var found)) return found;
            var id = resource == "clientes"
                ? await companies.AddClientAsync(node.Customer!, ct, preserveExistingBranchDetails: true)
                : await assets.SaveAsync(resource, node.Id, node.Input! with { ParentId = parent, ModelId = model, Version = node.Version }, ct);
            saved.Add(node.Key, id);
            if (node.Action == Link) linked++; else created++;
            return id;
        }
    }

    public async Task<(ClimateImportReceipt[] Rows, bool HasNext)> ListAsync(int page, CancellationToken ct)
    {
        assets.Require();
        var records = await Visible.AsNoTracking().OrderByDescending(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1)
            .Select(row => new ClimateImportReceipt(row.Id, row.Number, row.Kind, row.Origin, row.Author, row.Created,
                row.Lines, row.CreatedRecords, row.LinkedRecords, null)).ToArrayAsync(ct);
        return (records.Take(PageSize).ToArray(), records.Length > PageSize);
    }
    public async Task<ClimateImportReceipt> ReadAsync(Guid id, CancellationToken ct)
    {
        assets.Require();
        var row = await Visible.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "clima.importacao_consultar");
        await db.SaveChangesAsync(ct);
        return Receipt(row, true);
    }

    private ImportTicket Open(string? token)
    {
        const string expired = "A prévia expirou ou é inválida. Gere uma nova conferência.";
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2_000_000) throw new InvalidData(expired);
        try { return JsonSerializer.Deserialize<ImportTicket>(tokens.Unprotect(token)) ?? throw new InvalidData(expired); }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException) { throw new InvalidData(expired); }
    }
    private static string Fingerprint(Planned[] lines) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(lines)));
    private static string Describe(Planned row)
    {
        var components = new[] { (row.Client, "cliente"), (row.Place, "local"), (row.Room, "ambiente"), (row.Model, "modelo"), (row.Equipment, "equipamento") };
        var changes = components.Where(part => part.Item1 is { Action: not Keep }).Select(part => part.Item1!.Action + " " + part.Item2);
        var joined = string.Join(" · ", changes);
        return joined.Length == 0 ? "Sem alterações" : joined;
    }
    private static ClimateImportReceipt Receipt(ClimateAssetImport row, bool withResults) => new(row.Id, row.Number, row.Kind, row.Origin, row.Author,
        row.Created, row.Lines, row.CreatedRecords, row.LinkedRecords, withResults ? JsonSerializer.Deserialize<ClimateImportResultRow[]>(row.Result) : null);
}
