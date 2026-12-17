using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestIntakeInboxModel(PestIntake intake, PestCommercial commercial, Access access, PestWhatsAppSettings whatsApp) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "formulario")] public Guid? FormId { get; set; }
    [BindProperty(SupportsGet = true, Name = "origem")] public string? Origin { get; set; }
    [BindProperty] public PestIntakeAcceptance Input { get; set; } = new(0, null, false, null, null, null, null);
    [BindProperty] public string? Reason { get; set; }
    public PestIntakePage<PestIntakeRow>? Requests { get; private set; }
    public PestIntakeRequestDetail? Detail { get; private set; }
    public IReadOnlyList<PestChoice> Clients { get; private set; } = [];
    public IReadOnlyList<PestChoice> Sellers { get; private set; } = [];
    public IReadOnlyList<PestWhatsAppLink> WhatsAppLinks { get; private set; } = [];
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string FormsPath => Request.PathBase + PestIntake.Path;
    public string Root => FormsPath + "/solicitacoes";
    public string List(int page) => Address(null, page);
    public string RequestPath(Guid id, string? handler = null) => Address(id, CurrentPage, handler);

    public static string LocalTime(DateTimeOffset date) =>
        date.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture);

    private string Address(Guid? id, int page, string? handler = null) =>
        QueryHelpers.AddQueryString(id.HasValue ? $"{Root}/{id:D}" : Root,
            new Dictionary<string, string?>
            {
                ["q"] = Search, ["situacao"] = Status, ["formulario"] = FormId?.ToString("D"), ["origem"] = Origin,
                ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler
            });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros das solicitações.");
        if (id is Guid key) await LoadAsync(key, true, ct);
        else
        {
            Requests = await intake.InboxAsync(Search, Status, FormId, CurrentPage, ct, Origin);
            WhatsAppLinks = whatsApp.Links(access.CompanyId, access.BranchId);
        }
    }

    public async Task<IActionResult> OnPostAproveitarAsync([FromRoute] Guid id, CancellationToken ct)
    {
        intake.Require();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados para criar a oportunidade.");
            await intake.AcceptAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Solicitação aproveitada. A oportunidade está disponível no funil.";
            return LocalRedirect(RequestPath(id));
        }
        catch (InvalidData error) { return await ReopenAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ReopenAsync(id, error.Message, 409, ct); }
    }

    public async Task<IActionResult> OnPostRecusarAsync([FromRoute] Guid id, int version, CancellationToken ct)
    {
        intake.Require();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira o motivo e a revisão da solicitação.");
            await intake.RefuseAsync(id, version, Reason, ct);
            TempData["RegistroSalvo"] = "Recusa registrada no histórico da solicitação.";
            return LocalRedirect(RequestPath(id));
        }
        catch (InvalidData error) { return await ReopenAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ReopenAsync(id, error.Message, 409, ct); }
    }

    private async Task<IActionResult> ReopenAsync(Guid id, string error, int status, CancellationToken ct)
    {
        await LoadAsync(id, false, ct);
        return FormError(error, status);
    }

    private async Task LoadAsync(Guid id, bool setInput, CancellationToken ct)
    {
        Detail = await intake.RequestAsync(id, ct);
        if (Detail.Request.Status != PestIntake.Pending) return;
        if (setInput)
        {
            Input = Input with { Version = Detail.Version };
            if (Detail.Request.FormId is null)
                Input = Input with { ContactName = Detail.Request.Name, Site = Detail.Request.Site,
                    Demand = Detail.Demand.Length <= 2400 ? Detail.Demand : null };
        }
        Clients = await commercial.ClientsAsync(ct);
        Sellers = await commercial.SellersAsync(null, null, ct);
    }
}
