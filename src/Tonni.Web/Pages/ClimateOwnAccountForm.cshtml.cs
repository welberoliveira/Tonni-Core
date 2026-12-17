using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateOwnAccountFormModel(ClimateOwnAccounts service, ProductSession session, IWebHostEnvironment environment) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "aba")] public string? Tab { get; set; }
    [BindProperty] public ClimateOwnAccountInput Input { get; set; } = new(Guid.NewGuid(), 0, null, 1, null, null);
    public Guid? Id { get; private set; }
    private string Base => Request.PathBase + ClimateOwnAccounts.Path;
    public string Back => Link(Id is Guid id ? $"/{id:D}" : "");
    public string FormPath => Link(Id is Guid id ? $"/{id:D}/editar" : "/novo");
    private string Link(string suffix) => QueryHelpers.AddQueryString(Base + suffix,
        new Dictionary<string, string?> { ["aba"] = Tab, ["q"] = Search, ["p"] = PageNumber?.ToString() });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require();
        Id = id;
        if (id is Guid key)
        {
            var row = await service.GetAsync(key, ct);
            if (row.Accepted.HasValue || row.Cancelled.HasValue) return LocalRedirect(Back);
            Input = new(row.Id, row.Version, row.Business, row.PlannedPoints, row.Owner, row.Email,
                row.WhatsApp is { } phone ? "+" + phone : null, row.WhatsAppConsent);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require();
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da conta.");
            var saved = await service.SaveAsync(id, Input, session.PublicOrigin, environment.IsDevelopment(), ct);
            TempData["RegistroSalvo"] = id is null || Input.Renew ? "Convite incluído na fila de e-mail." : "Solicitação atualizada.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (InvalidData error) { return FormError(error.Message, 400); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
