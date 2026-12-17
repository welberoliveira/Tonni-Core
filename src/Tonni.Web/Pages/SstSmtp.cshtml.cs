using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SstSmtpModel(SstSmtpSettings service) : RecordForm
{
    [BindProperty] public SstSmtpInput Input { get; set; } = new(null, 587, SstSmtpPolicy.StartTls, null, null, null, null, false, 0);
    [BindProperty] public string? Recipient { get; set; }
    [BindProperty] public Guid Operation { get; set; }
    public string Root => Request.PathBase + SstSmtpSettings.Path;
    public SstSmtpSettingsView Settings { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        return Page();
    }

    public Task<IActionResult> OnPostAsync(CancellationToken ct) => SubmitAsync(false, ct);
    public Task<IActionResult> OnPostTestarAsync(CancellationToken ct) => SubmitAsync(true, ct);

    private async Task<IActionResult> SubmitAsync(bool test, CancellationToken ct)
    {
        service.Require();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do servidor e do destinatário.");
            if (test)
            {
                await service.TestAsync(new(Operation, Recipient, Input), ct);
                TempData["RegistroSalvo"] = "Teste SMTP na fila. Atualize o resultado após o processamento.";
            }
            else
            {
                await service.SaveAsync(Input, ct);
                TempData["RegistroSalvo"] = "Configuração SMTP salva.";
            }
            return LocalRedirect(Root);
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            if (error is ConcurrentEdit)
            {
                ModelState.Clear();
                await LoadAsync(ct);
            }
            else
            {
                Settings = await service.ReadAsync(ct);
                Input = Input with { Password = null };
                ModelState.Remove("Input.Password");
            }
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Settings = await service.ReadAsync(ct);
        Input = new(Settings.Host, Settings.Port, Settings.Security, Settings.Username, null, Settings.SenderName, Settings.SenderEmail,
            Settings.Enabled, Settings.Version);
        Operation = Guid.NewGuid();
    }
}
