using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimatePeriodReportFields
{
    public Guid Operation { get; set; }
    public Guid Client { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? Title { get; set; }
    public Guid[] Orders { get; set; } = [];
    public string[] Sections { get; set; } = [];
    public int Version { get; set; }
}

public sealed class ClimatePeriodReportFormModel(ClimatePeriodReports reports) : RecordForm
{
    [BindProperty] public ClimatePeriodReportFields Input { get; set; } = new();
    public Guid? ReportId { get; private set; }
    public string ReportPath => Request.PathBase + ClimatePeriodReports.Path;
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public ClimatePeriodReportOptions? Candidates { get; private set; }
    public bool MayValue => reports.MayValue;

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        ReportId = id;
        await LoadClientsAsync(ct);
        if (id is null)
        {
            var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
            var layout = await reports.DefaultsAsync(ct);
            Input = new() { Operation = Guid.NewGuid(), From = today.AddDays(-30), To = today,
                Sections = layout.Sections.Where(section => section.Enabled).Select(section => section.Key).ToArray() };
            return Page();
        }
        var current = await reports.ReadAsync(id.Value, ct);
        var row = current.Report;
        if (!current.MayChange || current.Layout.IncludesValue && !MayValue) return LocalRedirect($"{ReportPath}/{id:D}");
        Input = new() { Operation = row.Id, Version = row.Version, Title = row.Title, From = row.From, To = row.To, Client = row.ClientId,
            Orders = current.Orders.Select(order => order.Id).ToArray(),
            Sections = current.Layout.Sections.Where(section => section.Enabled).Select(section => section.Key).ToArray() };
        try { await SearchOrdersAsync(ct); }
        catch (InvalidData error) { return FormError(error.Message); }
        return Page();
    }

    public async Task<IActionResult> OnPostBuscarAsync(Guid? id, CancellationToken ct)
    {
        ReportId = id;
        await LoadClientsAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira as datas e o cliente do relatório.");
            await SearchOrdersAsync(ct);
            Input.Orders = Candidates!.Rows.Select(row => row.Id).ToArray();
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        ReportId = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos do rascunho.");
            var result = await reports.SaveAsync(id, new(Input.Operation, Input.Client, Input.From ?? default, Input.To ?? default,
                Input.Title, Input.Orders, Input.Sections, Input.Version), ct);
            TempData["RegistroSalvo"] = "Rascunho salvo.";
            return LocalRedirect($"{ReportPath}/{result:D}");
        }
        catch (InvalidData error) { return await FailAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await FailAsync(error.Message, 409, ct); }
    }

    private async Task LoadClientsAsync(CancellationToken ct) => Clients = await reports.ClientsAsync(ct);

    private async Task SearchOrdersAsync(CancellationToken ct) =>
        Candidates = await reports.CandidatesAsync(Input.Client, Input.From ?? default, Input.To ?? default, ct, Input.Orders);

    private async Task<IActionResult> FailAsync(string message, int status, CancellationToken ct)
    {
        await LoadClientsAsync(ct);
        if (Input.Client != Guid.Empty && Input.From.HasValue && Input.To.HasValue)
        {
            try { await SearchOrdersAsync(ct); }
            catch (InvalidData) { }
        }
        return FormError(message, status);
    }
}
