using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstTrainingRequestPassFormModel(SstTrainingRequestPortal portal, SstStructure structure, SstTrainings training) : RecordForm
{
    public sealed class Fields
    {
        public Guid Establishment { get; set; }
        public int Days { get; set; } = 7;
        public int Version { get; set; }
        public Guid Operation { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Site { get; set; }
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public SstTrainingPassRow? Existing { get; private set; }
    public SstTrainingPassSaved? Issued { get; private set; }
    public string PublicPath => Request.PathBase + SstTrainingRequestPortal.PublicPath;
    public string ListPath => Link();
    public string DetailPath(Guid id) => Link($"/{id:D}");
    public string Title => Issued is not null ? "Código emitido" : Existing is null ? "Novo código" : "Editar validade do código";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Existing is { } row)
        {
            if (!row.CanChange) return LocalRedirect(DetailPath(row.Id));
            Input.Establishment = row.EstablishmentId;
            Input.Days = Math.Clamp((int)Math.Ceiling((row.Expires - DateTimeOffset.UtcNow).TotalDays), 1, 30);
            Input.Version = row.Version;
        }
        else
        {
            Input.Establishment = Site.GetValueOrDefault();
            Input.Operation = Guid.NewGuid();
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a validade e o estabelecimento.");
            var saved = await portal.SaveAsync(id, new(Input.Establishment, Input.Days, Input.Version, Input.Operation), ct);
            if (saved.Code is not null) { Issued = saved; return Page(); }
            TempData["RegistroSalvo"] = id.HasValue ? "Validade atualizada." : "O código já foi emitido.";
            return LocalRedirect(DetailPath(saved.Id));
        }
        catch (InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
    }

    private string Link(string suffix = "") =>
        QueryHelpers.AddQueryString(Request.PathBase + SstTrainingRequestPortal.Path + suffix, new Dictionary<string, string?>
        { ["pai"] = Site?.ToString("D"), ["p"] = PageNumber is > 1 ? PageNumber.ToString() : null });

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        training.RequireAdmin();
        if (id is Guid existing) Existing = await portal.DetailAsync(existing, ct);
        else Sites = await structure.OptionsAsync(SstStructure.Groups, ct);
    }
}
