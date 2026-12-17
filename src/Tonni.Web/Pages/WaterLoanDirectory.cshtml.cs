using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterLoanDirectoryModel(WaterLoans loans, WaterVessels vessels) : WaterVesselPage
{
    protected override string Resource => "comodato";
    [BindProperty] public WaterLoanIssue Issue { get; set; } = new(Guid.Empty, 0);
    [BindProperty] public WaterLoanReturn Return { get; set; } = new(Guid.Empty, 0, 1, null);
    public WaterLoanPage? Results { get; private set; }
    public WaterLoanView? Detail { get; private set; }
    public VesselPreview? IssuePreview { get; private set; }
    public VesselPreview? ReturnPreview { get; private set; }
    public IReadOnlyList<VesselMovementView> History { get; private set; } = [];
    public IReadOnlyList<VesselChoice> Clients { get; private set; } = [];
    public IReadOnlyList<VesselChoice> Types { get; private set; } = [];

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do comodato.");
        if (id.HasValue)
        {
            await LoadAsync(id.Value, ct);
            Issue = new(Guid.NewGuid(), Detail!.Item.Version);
            Return = new(Guid.NewGuid(), Detail.Item.Version, 1, null);
        }
        else
        {
            Results = await loans.ListAsync(Client, Vessel, Status, Search, Index, ct);
            Clients = await vessels.ClientsAsync(ct);
            Types = await vessels.TypesAsync(ct);
        }
    }

    public async Task<IActionResult> OnGetTermoAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var document = await loans.DocumentAsync(id, ct);
        return File(document.Content, "application/pdf", document.Name);
    }

    public Task<IActionResult> OnPostPreverEntregaAsync([FromRoute] Guid id, CancellationToken ct) => ProcessAsync(id, true, true, ct);
    public Task<IActionResult> OnPostEntregarAsync([FromRoute] Guid id, CancellationToken ct) => ProcessAsync(id, true, false, ct);
    public Task<IActionResult> OnPostPreverRetornoAsync([FromRoute] Guid id, CancellationToken ct) => ProcessAsync(id, false, true, ct);
    public Task<IActionResult> OnPostDevolverAsync([FromRoute] Guid id, CancellationToken ct) => ProcessAsync(id, false, false, ct);

    public async Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, string? reason, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a justificativa.");
            await loans.CancelAsync(id, version, reason, ct);
            TempData["RegistroSalvo"] = "Comodato cancelado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { return await ReviewAsync(id, error.Message, StatusCodes.Status409Conflict, ct); }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(id, error.Message, StatusCodes.Status400BadRequest, ct); }
    }

    private async Task<IActionResult> ProcessAsync(Guid id, bool issue, bool preview, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da movimentação.");
            if (preview)
            {
                await LoadAsync(id, ct);
                if (issue)
                {
                    IssuePreview = await loans.PreviewIssueAsync(id, Issue, ct);
                    Issue = Issue with { Confirmation = IssuePreview.Signature };
                    ModelState.Remove("Issue.Confirmation");
                }
                else
                {
                    ReturnPreview = await loans.PreviewReturnAsync(id, Return, ct);
                    Return = Return with { Confirmation = ReturnPreview.Signature };
                    ModelState.Remove("Return.Confirmation");
                }
                return Page();
            }
            if (issue) await loans.IssueAsync(id, Issue, ct);
            else await loans.ReturnAsync(id, Return, ct);
            TempData["RegistroSalvo"] = issue ? "Entrega do comodato registrada." : "Devolução registrada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error) { return await ReviewAsync(id, error.Message, StatusCodes.Status409Conflict, ct); }
        catch (Tonni.Application.InvalidData error) { return await ReviewAsync(id, error.Message, StatusCodes.Status400BadRequest, ct); }
    }

    private async Task<IActionResult> ReviewAsync(Guid id, string message, int status, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Issue = new(Guid.NewGuid(), Detail!.Item.Version);
        Return = new(Guid.NewGuid(), Detail.Item.Version, Math.Max(1, Return.Quantity), Return.Condition);
        foreach (var name in new[] { "Issue.Operation", "Issue.Version", "Issue.Confirmation", "Return.Operation", "Return.Version", "Return.Confirmation" })
            ModelState.Remove(name);
        return FormError(message, status);
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await loans.GetAsync(id, ct);
        History = (await vessels.LedgerAsync(null, null, null, id, null, null, 1, ct)).Items;
    }
}
