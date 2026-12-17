using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestIntakeFormModel(PestIntake intake) : RecordForm
{
    [BindProperty] public PestIntakeFormInput Input { get; set; } = new(Guid.Empty, null, null);
    public bool Editing { get; private set; }
    private Guid? Id { get; set; }
    private string Root => Request.PathBase + PestIntake.Path;
    private string Address(Guid? id) => QueryHelpers.AddQueryString(id.HasValue ? $"{Root}/{id:D}" : Root,
        new Dictionary<string, string?> { ["q"] = Search, ["arquivados"] = Archived ? "true" : null, ["p"] = PageNumber?.ToString() });
    public string Back => Address(Id);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        intake.Require();
        Editing = id.HasValue;
        Id = id;
        if (id is Guid form)
        {
            var detail = await intake.FormAsync(form, ct);
            Input = new(Guid.Empty, detail.Form.Title, detail.Form.Introduction, detail.Form.Version);
        }
        else Input = new(Guid.NewGuid(), null, null);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        intake.Require();
        Editing = id.HasValue;
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do formulário.");
            var saved = await intake.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Formulário salvo.";
            return LocalRedirect(Address(saved));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
