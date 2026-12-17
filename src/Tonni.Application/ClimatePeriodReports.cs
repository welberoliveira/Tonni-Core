using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimatePeriodReportInput(Guid Operation, Guid Client, DateOnly From, DateOnly To, string? Title,
    Guid[]? Orders, string[]? Sections, int Version = 0);
public sealed record ClimatePeriodReportRow
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public string Title { get; init; } = "";
    public Guid ClientId { get; init; }
    public string Client { get; init; } = "";
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
    public int OrderCount { get; init; }
    public int Version { get; init; }
    public DateTimeOffset? Issued { get; init; }
    public bool Archived { get; init; }
    public string Code => RecordCode.Format(Number, ClimatePeriodReports.Prefix);
    public string Status => Archived ? "Arquivado" : Issued.HasValue ? "Emitido" : "Rascunho";
}
public sealed record ClimatePeriodReportList(IReadOnlyList<ClimatePeriodReportRow> Rows, int Total, int Page, int PageSize);
public sealed record ClimatePeriodReportOrderRow(Guid Id, ushort Number, string Title, DateTimeOffset Closed)
{
    public string Code => RecordCode.Format(Number, RecordCode.OrderPrefix);
}
public sealed record ClimatePeriodReportOptions(IReadOnlyList<ClimatePeriodReportOrderRow> Rows, bool More);
public sealed record ClimatePeriodReportDetail(ClimatePeriodReportRow Report, ClimateReportLayout Layout, IReadOnlyList<ClimatePeriodReportOrderRow> Orders)
{
    public bool MayChange => !Report.Archived && !Report.Issued.HasValue;
}
public sealed record ClimatePeriodReportCheck(int Version, string Digest);
public sealed record ClimatePeriodReportSelection(Guid Id, int Version);
public sealed record ClimatePeriodReportArchive(ClimatePeriodReportSelection[]? Selection, bool Archived);
public sealed record ClimatePeriodReportPdf(byte[] Content, string Name, string Digest, int Version);

public sealed class ClimatePeriodReports(TonniDb db, Access access, AccessService audit, Product product, WorkService work, CompanyService company)
{
    public const string Path = "/relatorios/consolidados";
    public const string Title = "Relatórios do período";
    public const string Prefix = "RP";
    public const int OrderLimit = 100;
    public const int DefaultSize = 30;
    public static IReadOnlyList<int> Sizes { get; } = [10, 25, 30, 50, 100];
    private const int PdfLimit = 8 * 1024 * 1024;

    public static bool CanRead(AllowedUnit unit) => unit.Active && unit.Can(Permission.Reports)
        && ClimatePermissions.CanOrder(unit, ClimatePermissions.OrdersRead);
    public bool MayValue => access.Unit.Can(Permission.Finance);
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<T> Local<T>(IQueryable<T> items) where T : class, IBranchRecord =>
        items.Where(row => row.CompanyId == Company && row.BranchId == Branch);
    private IQueryable<ClimatePeriodReportOrder> Links => Local(db.ClimatePeriodReportOrders);
    private IQueryable<ClimatePeriodReport> Visible
    {
        get
        {
            var reports = Local(db.ClimatePeriodReports);
            if (access.Unit.Administrator) return reports;
            var actor = access.User.Id;
            return reports.Where(row => row.AuthorId == actor && !Links.Any(link => link.ReportId == row.Id
                && !db.Orders.Any(order => order.Id == link.OrderId && order.CompanyId == row.CompanyId && order.BranchId == row.BranchId
                    && order.ClientUnitId == row.ClientUnitId && order.AssignedId == actor)));
        }
    }

    private IQueryable<ClimatePeriodReportRow> Rows =>
        from report in Visible.AsNoTracking()
        join unit in Local(db.ClientUnits) on report.ClientUnitId equals unit.Id
        join client in db.Clients on unit.ClientId equals client.Id
        select new ClimatePeriodReportRow
        {
            Id = report.Id, Number = report.Number, Title = report.Title, ClientId = unit.Id, Client = client.Name,
            From = report.From, To = report.To, OrderCount = Links.Count(link => link.ReportId == report.Id), Version = report.Version,
            Issued = report.Issued, Archived = report.Archived
        };

    private void Require()
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!CanRead(access.Unit)) throw new AccessDenied();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
    }

    public async Task<ClimatePeriodReportList> ListAsync(string? text, bool archived, int page, int pageSize, CancellationToken ct)
    {
        Require();
        if (!Sizes.Contains(pageSize) || page is < 1 or > 10000) throw new InvalidData("Selecione uma paginação válida.");
        var term = CompanyService.Text(text, "Busca", 150, false);
        var query = Rows.Where(row => row.Archived == archived);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, Prefix);
            query = query.Where(row => row.Title.Contains(term) || row.Client.Contains(term) || row.Number == number);
        }
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(row => row.Number).Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
        await LogAsync(Branch, "clima.relatorio_periodo_listar", ct);
        return new(rows, total, page, pageSize);
    }

    public Task<IReadOnlyList<ClientOption>> ClientsAsync(CancellationToken ct)
    {
        Require();
        return company.OperationClientsAsync(ct);
    }

    public async Task<ClimateReportLayout> DefaultsAsync(CancellationToken ct)
    {
        Require();
        var layout = (await ClimateReportPolicy.ForCompanyAsync(db, Company, ct))?.Layout ?? ClimateReportLayout.Default();
        return MayValue ? layout : layout with
        {
            Sections = layout.Sections.Select(section => section.Key == ClimateReportLayout.Value ? section with { Enabled = false } : section).ToArray()
        };
    }

    public async Task<ClimatePeriodReportOptions> CandidatesAsync(Guid client, DateOnly from, DateOnly to, CancellationToken ct, Guid[]? currentSelection = null)
    {
        Require();
        var range = Dates(from, to);
        await ActiveClientAsync(client, ct);
        var candidates = CandidateOrders(client, range.Start, range.End);
        var selection = currentSelection?.Take(OrderLimit).ToArray() ?? [];
        var sorted = selection.Length == 0 ? candidates.OrderBy(row => row.Closed)
            : candidates.OrderByDescending(row => selection.Contains(row.Id)).ThenBy(row => row.Closed);
        var rows = await sorted.ThenBy(row => row.SequenceNumber).Take(OrderLimit + 1).Select(row => new ClimatePeriodReportOrderRow(row.Id, row.SequenceNumber, row.Title, row.Closed!.Value)).ToArrayAsync(ct);
        await LogAsync(client, "clima.relatorio_periodo_buscar_ordens", ct);
        return new(rows.Take(OrderLimit).ToArray(), rows.Length > OrderLimit);
    }

    private IQueryable<WorkOrder> CandidateOrders(Guid client, DateTimeOffset start, DateTimeOffset end)
    {
        var manager = access.Unit.Administrator;
        var actor = access.User.Id;
        return Local(db.Orders.AsNoTracking()).Where(row => row.ClientUnitId == client && !row.Archived
            && row.Closed >= start && row.Closed < end && (manager || row.AssignedId == actor));
    }

    public async Task<ClimatePeriodReportDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Rows.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var layout = await ReadLayoutAsync(id, ct);
        var orders = await (from selected in Links.AsNoTracking()
                            join order in Local(db.Orders.AsNoTracking()) on selected.OrderId equals order.Id
                            where selected.ReportId == id
                            orderby order.Closed, order.SequenceNumber
                            select new ClimatePeriodReportOrderRow(order.Id, order.SequenceNumber, order.Title, order.Closed ?? order.Due))
            .ToArrayAsync(ct);
        await LogAsync(id, "clima.relatorio_periodo_consultar", ct);
        return new(row, layout, orders);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimatePeriodReportInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var period = Dates(input.From, input.To);
        var title = CompanyService.Text(input.Title, "Título do relatório", 150, true);
        var selected = input.Orders ?? [];
        var sections = input.Sections ?? [];
        if (selected.Length > OrderLimit || selected.Distinct().Count() != selected.Length || selected.Contains(Guid.Empty))
            throw new InvalidData($"Selecione até {OrderLimit} ordens distintas.");
        if (sections.Any(key => key is null || !ClimateReportLayout.Labels.ContainsKey(key)) || sections.Distinct().Count() != sections.Length)
            throw new InvalidData("Selecione apenas seções do relatório, sem repetições.");
        if (sections.Contains(ClimateReportLayout.Value)) access.Require(Permission.Finance);
        if (input.Operation == Guid.Empty && id is null) throw new InvalidData("Reabra o formulário para criar o rascunho.");
        var key = id ?? input.Operation;
        var submission = Digest(JsonSerializer.SerializeToUtf8Bytes(new
        {
            input.Client, input.From, input.To, title, Orders = selected.Order(), Sections = sections.Order(StringComparer.Ordinal)
        }));
        var record = await Visible.SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id is null && record is not null)
        {
            if (record.Submission == submission) return key;
            throw new ConcurrentEdit("Esta operação de cadastro já foi utilizada.");
        }
        if (id.HasValue)
        {
            if (record is null) throw new MissingRecord();
            if (record.Version != input.Version) throw new ConcurrentEdit("O rascunho mudou. Reabra o formulário.");
            if (record.Archived || record.Issued.HasValue) throw new InvalidData("Somente rascunhos ativos podem ser editados.");
            RequireValue(Layout(record.Layout));
        }

        await ActiveClientAsync(input.Client, ct);
        if (await CandidateOrders(input.Client, period.Start, period.End).CountAsync(row => selected.Contains(row.Id), ct) != selected.Length)
            throw new InvalidData("Selecione somente ordens concluídas do cliente e do período informados.");
        var inherited = record is null ? await DefaultsAsync(ct) : Layout(record.Layout);
        var layout = inherited with { Sections = inherited.Sections.Select(section => section with { Enabled = sections.Contains(section.Key) }).ToArray() };
        if (record is null)
        {
            var sequence = await Local(db.ClimatePeriodReports).MaxAsync(row => (ushort?)row.Number, ct);
            if (sequence == ushort.MaxValue) throw new InvalidData("A sequência de relatórios da filial atingiu o limite.");
            record = new() { Id = key, CompanyId = Company, BranchId = Branch, Number = (ushort)(sequence.GetValueOrDefault() + 1),
                AuthorId = access.User.Id, Submission = submission };
            db.ClimatePeriodReports.Add(record);
        }
        else record.Version++;

        var saved = await Links.Where(row => row.ReportId == key).ToArrayAsync(ct);
        db.ClimatePeriodReportOrders.RemoveRange(saved.Where(row => !selected.Contains(row.OrderId)));
        var missing = selected.Except(saved.Select(row => row.OrderId)).Select(order => new ClimatePeriodReportOrder
        {
            CompanyId = Company, BranchId = Branch, ReportId = key, OrderId = order
        });
        db.ClimatePeriodReportOrders.AddRange(missing);
        record.Title = title;
        record.ClientUnitId = input.Client;
        record.From = input.From;
        record.To = input.To;
        record.Layout = layout.Serialize();
        record.Changed = DateTimeOffset.UtcNow;
        await LogAsync(key, id is null ? "clima.relatorio_periodo_cadastrar" : "clima.relatorio_periodo_editar", ct);
        return key;
    }

    public async Task<ClimatePeriodReportPdf> PreviewAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Rows.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var result = await PrepareAsync(row, await ReadLayoutAsync(id, ct), ct);
        await LogAsync(id, "clima.relatorio_periodo_prever", ct);
        return result;
    }

    public async Task IssueAsync(Guid id, ClimatePeriodReportCheck input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.Digest is not { Length: 64 } || !input.Digest.All(Uri.IsHexDigit))
            throw new InvalidData("Gere uma nova prévia para confirmar a emissão.");
        var record = await Visible.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var layout = Layout(record.Layout);
        RequireValue(layout);
        if (record.Issued.HasValue && record.IssueDigest == input.Digest) return;
        if (record.Version != input.Version) throw new ConcurrentEdit("O rascunho mudou. Gere uma nova prévia.");
        var row = await Rows.SingleAsync(item => item.Id == id, ct);
        var prepared = await PrepareAsync(row, layout, ct);
        if (prepared.Digest != input.Digest) throw new ConcurrentEdit("As ordens ou a marca da empresa mudaram. Gere uma nova prévia.");
        record.Pdf = prepared.Content;
        record.IssueDigest = prepared.Digest;
        record.Issued = record.Changed = DateTimeOffset.UtcNow;
        record.Version++;
        await LogAsync(id, "clima.relatorio_periodo_emitir", ct);
    }

    public async Task<ClimatePeriodReportPdf> DownloadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var record = await Visible.AsNoTracking().Where(row => row.Id == id && row.Issued != null)
            .Select(row => new { row.Pdf, row.Layout, row.Number, row.Version, row.IssueDigest }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        RequireValue(Layout(record.Layout));
        await LogAsync(id, "clima.relatorio_periodo_exportar", ct);
        return new(record.Pdf ?? throw new MissingRecord(), FileName(record.Number), record.IssueDigest!, record.Version);
    }

    public async Task ArchiveAsync(ClimatePeriodReportArchive input, CancellationToken ct)
    {
        await LockAsync(ct);
        var selected = input.Selection ?? [];
        if (selected.Length is < 1 or > 100 || selected.Any(item => item is null || item.Id == Guid.Empty)
            || selected.Select(item => item.Id).Distinct().Count() != selected.Length) throw new InvalidData("Selecione relatórios distintos desta página.");
        var ids = selected.Select(item => item.Id).ToArray();
        var records = await Visible.Where(row => ids.Contains(row.Id))
            .Select(row => new { row.Id, row.Version, row.Archived, row.Layout }).ToArrayAsync(ct);
        if (records.Length != ids.Length) throw new MissingRecord();
        if (records.Any(row => selected.Single(item => item.Id == row.Id).Version != row.Version))
            throw new ConcurrentEdit("A seleção mudou. Atualize a lista antes de continuar.");
        foreach (var record in records) RequireValue(Layout(record.Layout));
        var edited = records.Where(row => row.Archived != input.Archived).Select(row => row.Id).ToArray();
        if (edited.Length == 0) return;
        var now = DateTimeOffset.UtcNow;
        var updated = await Visible.Where(row => edited.Contains(row.Id)).ExecuteUpdateAsync(setters => setters
            .SetProperty(row => row.Archived, input.Archived).SetProperty(row => row.Changed, now)
            .SetProperty(row => row.Version, row => row.Version + 1), ct);
        if (updated != edited.Length) throw new ConcurrentEdit("A seleção mudou. Atualize a lista antes de continuar.");
        foreach (var id in edited)
            audit.Log(id, input.Archived ? "clima.relatorio_periodo_arquivar" : "clima.relatorio_periodo_restaurar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<byte[]> ExampleAsync(CancellationToken ct)
    {
        var layout = await DefaultsAsync(ct);
        var brand = await BrandAsync(ct);
        return PdfReport.CreateStyled(Title,
            [new("Exemplo com dados fictícios · Mercado Exemplo · 01/03/2026 a 31/03/2026"),
                new("Ordem OS012", KeepWithNext: true), .. ClimateOrderReport.ExampleLines(layout),
                new(""), new("Ordem OS013", KeepWithNext: true), .. ClimateOrderReport.ExampleLines(layout, secondOrder: true)],
            footerLine: layout.Footer, brand: brand);
    }

    private async Task<ClimatePeriodReportPdf> PrepareAsync(ClimatePeriodReportRow report, ClimateReportLayout layout, CancellationToken ct)
    {
        RequireValue(layout);
        if (report.Archived || report.Issued.HasValue) throw new InvalidData("Abra um rascunho ativo para preparar a emissão.");
        if (report.OrderCount == 0) throw new InvalidData("Selecione ao menos uma ordem concluída para gerar o PDF.");
        await ActiveClientAsync(report.ClientId, ct);
        var range = Dates(report.From, report.To);
        var selected = Links.Where(row => row.ReportId == report.Id).Select(row => row.OrderId);
        var orders = await CandidateOrders(report.ClientId, range.Start, range.End).Where(row => selected.Contains(row.Id))
            .OrderBy(row => row.Closed).ThenBy(row => row.SequenceNumber).Select(row => row.Id).ToArrayAsync(ct);
        if (orders.Length != report.OrderCount) throw new InvalidData("Uma ordem da seleção mudou. Edite o rascunho e confira as ordens elegíveis.");
        var lines = new List<ReportLine>
        {
            new($"{report.Code} · {report.Client}"),
            new($"Período de {report.From:dd/MM/yyyy} a {report.To:dd/MM/yyyy} · {orders.Length} OS"),
            new("")
        };
        var evidenceBytes = 0L;
        foreach (var order in orders)
        {
            var view = await work.GetAsync(order, false, ct);
            if (view.Order.Closed is not { } closed || closed < range.Start || closed >= range.End
                || view.Order.Archived || view.Order.ClientUnitId != report.ClientId)
                throw new ConcurrentEdit("Uma ordem da seleção mudou. Gere uma nova prévia.");
            var source = view.History.Where(item => !item.Held && item.Stage == "historico").MaxBy(item => item.ResultVersion)
                ?? view.History.Where(item => !item.Held).MaxBy(item => item.ResultVersion);
            if (source is null)
                throw new InvalidData($"A ordem {view.Order.Number} não tem histórico disponível para o relatório.");
            lines.Add(new($"Ordem {view.Order.Number}", new ReportColor(196, 221, 237), KeepWithNext: true));
            lines.Add(new("Concluída em " + ClimateOrderTiming.Stamp(closed)));
            var details = await ClimateOrderReport.ComposeAsync(db, view, source, layout, ct);
            evidenceBytes += details.Sum(line => (long)(line.Figure?.Image.Jpeg.Length ?? 0));
            if (evidenceBytes > PdfLimit) throw new InvalidData("As evidências excedem 8 MB. Reduza a seleção ou desmarque as fotos.");
            lines.AddRange(details);
            lines.Add(new(""));
        }
        var pdf = PdfReport.CreateStyled(report.Title, lines, footerLine: layout.Footer, brand: await BrandAsync(ct));
        if (pdf.Length > PdfLimit) throw new InvalidData("O PDF excede 8 MB. Reduza a seleção ou desmarque as fotos.");
        return new(pdf, FileName(report.Number), Digest(pdf), report.Version);
    }

    private async Task<ReportBrand> BrandAsync(CancellationToken ct)
    {
        var companyBrand = await ClimateCompanyIdentity.ForDocumentAsync(db, Company, ct);
        return ClimateOrderReport.Brand(companyBrand.Brand, access.Unit.Company);
    }

    private async Task<ClimateReportLayout> ReadLayoutAsync(Guid id, CancellationToken ct) =>
        Layout(await Visible.AsNoTracking().Where(row => row.Id == id).Select(row => row.Layout).SingleAsync(ct));

    private static (DateTimeOffset Start, DateTimeOffset End) Dates(DateOnly from, DateOnly to)
    {
        if (from.Year is < 2000 or > 2100 || to.Year > 2100 || to < from || to.DayNumber - from.DayNumber > 365)
            throw new InvalidData("Informe um período válido de até 366 dias.");
        return (ClimateAgenda.StartOfLocalDay(from), ClimateAgenda.StartOfLocalDay(to.AddDays(1)));
    }

    private async Task ActiveClientAsync(Guid client, CancellationToken ct)
    {
        if (!await Local(db.ClientUnits).AnyAsync(row => row.Id == client && row.Active, ct))
            throw new InvalidData("Selecione um cliente ativo desta filial.");
    }

    private void RequireValue(ClimateReportLayout layout)
    {
        if (layout.IncludesValue) access.Require(Permission.Finance);
    }

    private static ClimateReportLayout Layout(string value) => ClimateReportLayout.Read(value) ?? throw new MissingRecord();
    private static string Digest(byte[] value) => Convert.ToHexString(SHA256.HashData(value));
    private static string FileName(ushort number) => $"{RecordCode.Format(number, Prefix)}-relatorio.pdf";
    private Task<int> LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        return db.SaveChangesAsync(ct);
    }
}
