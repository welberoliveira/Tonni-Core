using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstExamContactModel(SstExamNotices notices) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "exame")] public Guid? Exam { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnTo { get; set; }
    [BindProperty] public string? Email { get; set; }
    [BindProperty] public int Version { get; set; }
    public SstExamContactView Contact { get; private set; } = null!;
    public bool FromSignature => LocalReturn(ReturnTo, "/epis/assinaturas") is not null;
    public string Back => LocalReturn(ReturnTo, "/epis/assinaturas") ?? (Exam is Guid exam ? $"{Request.PathBase}/exames/{exam:D}" : $"{Request.PathBase}/trabalhadores/{Contact.Worker:D}");
    public string FormAddress => QueryHelpers.AddQueryString($"{Request.PathBase}/trabalhadores/{Contact.Worker:D}/contato-convocacao",
        new Dictionary<string, string?> { ["exame"] = Exam?.ToString("D"), ["voltar"] = LocalReturn(ReturnTo, "/epis/assinaturas") });

    public async Task OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o trabalhador e o exame.");
        Contact = await notices.ReadContactAsync(id, ct);
        Email = Contact.Email;
        Version = Contact.Version;
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Contact = await notices.ReadContactAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do contato.");
            await notices.SaveContactAsync(id, new(Email, Version), ct);
            TempData["RegistroSalvo"] = FromSignature ? "E-mail do trabalhador atualizado." : "Contato para convocação atualizado.";
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
