using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed record AuditLogRow(DateTimeOffset Date, string Action, string Result, string? Actor, string? Detail);

public sealed class AuditLogModel(TonniDb db, Access access, AccessService security, Product product, ClimateAuditDirectory climate) : PageModel
{
    public static IReadOnlyList<string> ResultFilters { get; } = ["ok", "permitido", "restrito", "falha"];
    public Product Product => product;
    public bool CanSeeLogistics => product.Slug=="logistica" && ExpansionCatalog.For("logistica")?.Resource("auditoria-logistica") is {} page
        && ExpansionDirectory.MayRead(page,"logistica",access.Unit);
    public IReadOnlyList<AuditLogRow> Rows { get; private set; } = [];
    public string? Result { get; private set; }
    public int PageNumber { get; private set; }
    public bool HasNext { get; private set; }
    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    private const int LegacyPageSize = 30;
    public bool Climate => product.Slug == "climatizacao";
    public bool OwnClimateHistory => Climate && !access.Unit.Administrator;
    public ClimateAuditPage? ClimatePage { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public ClientOption? SelectedClient => ClientId is Guid id ? Clients.SingleOrDefault(row => row.LocalId == id) : null;
    public string? Kind { get; private set; }
    public Guid? ClientId { get; private set; }
    public int FirstItem => ClimatePage is { Rows.Count: > 0 } page ? (page.Page - 1) * page.Size + 1 : 0;
    public int LastItem => ClimatePage is { Rows.Count: > 0 } page ? FirstItem + page.Rows.Count - 1 : 0;

    public string ClimateLink(int? page = null, bool removeClient = false) =>
        QueryHelpers.AddQueryString(Request.PathBase + "/auditoria", new Dictionary<string, string?>
        {
            ["inicio"] = From.ToString("yyyy-MM-dd"), ["fim"] = To.ToString("yyyy-MM-dd"), ["tipo"] = Kind,
            ["resultado"] = Result, ["cliente"] = removeClient ? null : ClientId?.ToString("D"),
            ["tamanho"] = ClimatePage?.Size.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["p"] = page?.ToString(System.Globalization.CultureInfo.InvariantCulture)
        });

    public async Task<IActionResult> OnGetAsync(DateOnly? inicio, DateOnly? fim, string? resultado, int? p, string? formato,
        string? tipo, Guid? cliente, int? tamanho, CancellationToken ct)
    {
        if (Climate)
        {
            Response.Headers.CacheControl = "no-store";
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da auditoria.");
            return await ClimateAsync(new(inicio, fim, tipo, resultado, cliente, p, tamanho), formato == "csv", ct);
        }
        access.RequireAdmin();
        var today = DateOnly.FromDateTime(DateTime.Now);
        From = inicio ?? today.AddDays(-29);
        To = fim ?? today;
        if (!ModelState.IsValid || From > To || To.DayNumber - From.DayNumber > 365 || To == DateOnly.MaxValue)
            throw new Tonni.Application.InvalidData("Informe um período válido de até 366 dias.");
        if (resultado is not null && !ResultFilters.Contains(resultado)) throw new Tonni.Application.InvalidData("Selecione um resultado válido.");
        Result = resultado;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        var start = new DateTimeOffset(From.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)).ToUniversalTime();
        var end = new DateTimeOffset(To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)).ToUniversalTime();
        var events = db.Audit.AsNoTracking().Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId
            && item.Created >= start && item.Created < end);
        if (Result is not null) events = events.Where(item => item.Result == Result);
        var query = from item in events
                    join account in db.Accounts.AsNoTracking() on item.ActorId equals account.Id into names
                    from account in names.DefaultIfEmpty()
                    orderby item.Created descending, item.Id
                    select new AuditLogRow(item.Created, item.Action, item.Result, account == null ? null : account.Name, item.Detail);
        if (formato == "csv")
        {
            var rows = await query.Take(10001).ToListAsync(ct);
            if (rows.Count > 10000) throw new Tonni.Application.InvalidData("Reduza o período para exportar até 10.000 eventos.");
            var csv = new StringBuilder("Data;Ação;Resultado;Usuário;Observação\r\n");
            foreach (var row in rows)
                csv.AppendLine(string.Join(';', Ui.CsvCell(Ui.Date(row.Date)), Ui.CsvCell(Ui.AuditAction(product, row.Action)),
                    Ui.CsvCell(Ui.AuditResult(row.Result)), Ui.CsvCell(Ui.AuditActor(row.Action, row.Actor)), Ui.CsvCell(row.Detail ?? "")));
            security.Log(Guid.Empty, "auditoria.exportar");
            await db.SaveChangesAsync(ct);
            return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "auditoria-tonni.csv");
        }
        var page = await query.Skip((PageNumber - 1) * LegacyPageSize).Take(LegacyPageSize + 1).ToListAsync(ct);
        HasNext = page.Count > LegacyPageSize;
        Rows = page.Take(LegacyPageSize).ToArray();
        return Page();
    }

    private async Task<IActionResult> ClimateAsync(ClimateAuditFilter filter, bool export, CancellationToken ct)
    {
        var page = await climate.ReadAsync(filter, export, ct);
        if (export)
        {
            var csv = new StringBuilder("Quando;Autor;Tipo;Item;Mudanças;Resultado\r\n");
            foreach (var row in page.Rows)
                csv.AppendLine(string.Join(';', Ui.CsvCell(Ui.Date(row.Date)), Ui.CsvCell(Ui.AuditActor(row.Action, row.Actor)),
                    Ui.CsvCell(ClimateAuditDirectory.Kinds[row.Kind]), Ui.CsvCell(ClimateItem(row)), Ui.CsvCell(ClimateChange(row)),
                    Ui.CsvCell(Ui.AuditResult(row.Result))));
            return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
                "text/csv; charset=utf-8", "auditoria-tonni-climatizacao.csv");
        }

        ClimatePage = page;
        From = page.Start;
        To = page.End;
        Kind = filter.Kind;
        Result = filter.Result;
        ClientId = filter.Client;
        Clients = await climate.ClientsAsync(ct);
        PageNumber = page.Page;
        HasNext = page.Page * page.Size < page.Total;
        return Page();
    }

    public static string ClimateItem(ClimateAuditEvent row) => row.Item is { } item && row.ClientName is { } client
        ? $"{item} · {client}" : row.Item ?? row.ClientName ?? ClimateAuditDirectory.Kinds[row.Kind];

    public string ClimateChange(ClimateAuditEvent row) => row.Detail is { Length: > 0 } detail
        ? $"{Ui.AuditAction(product, row.Action)} · {detail}" : Ui.AuditAction(product, row.Action);
}
