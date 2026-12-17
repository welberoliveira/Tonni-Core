using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel
{
    public StoreMenu? MenuSetup { get; private set; }
    public StoreBilling? Billing { get; private set; }
    public string? StoreError { get; private set; }
    public bool MayOpenBilling => services.GetService<Product>()?.Slug == "oticas"
        && services.GetRequiredService<Access>().Unit is { Administrator:true } unit
        && unit.Can(Permission.Finance) && unit.Can(Permission.Clients);

    private async Task<IActionResult> LoadStoreOfficeAsync(string key, string? target, Guid? notice, CancellationToken ct)
    {
        var directory = services.GetRequiredService<ExpansionDirectory>();
        Resource = directory.Resolve(key);
        if (key == StoreMenu.Key) MenuSetup = await directory.MenuAsync(target,ct);
        else
        {
            var protection = services.GetRequiredService<IDataProtectionProvider>();
            try { Billing = await directory.StoreBillingAsync(notice,protection,ct); }
            catch (InvalidData error) when (notice.HasValue)
            {
                StoreError = error.Message;
                Billing = await directory.StoreBillingAsync(null,protection,ct);
            }
        }
        return Page();
    }

    public async Task<IActionResult> OnPostLojaAsync(string resource,string modo,string? alvo,Guid? aviso,CancellationToken ct)
    {
        if (services.GetService<Product>()?.Slug != "oticas" || resource is not (StoreMenu.Key or StoreBilling.Key))
            return NotFound();
        var d = services.GetRequiredService<ExpansionDirectory>();
        var path = Request.PathBase + "/gestao/" + resource;
        try
        {
            var (input,uploads) = await ExpansionForms.ReadAsync(Request,services.GetRequiredService<Access>(),ct);
            if (uploads.Length != 0 || input.Grids?.Count > 0) throw new InvalidData("Confira o formulário.");
            if (resource == StoreMenu.Key)
            {
                if (string.IsNullOrWhiteSpace(alvo) || modo is not ("salvar" or "restaurar")) throw new InvalidData("Escolha a loja ou o operador e a ação do menu.");
                await d.SaveMenuAsync(alvo,modo == "restaurar",input,ct);
                TempData["ExpansionNotice"] = modo == "salvar" ? "Visibilidade do menu atualizada." : "Preferências do menu restauradas.";
                return LocalRedirect(path + QueryString.Create("alvo",alvo));
            }
            var result = await d.ChangeStoreBillingAsync(modo,aviso,input,services.GetRequiredService<IDataProtectionProvider>(),ct);
            TempData["ExpansionNotice"] = modo switch
            {
                _ when result == -1 => "Essa solicitação já foi processada.",
                "salvar" => "Configuração salva. Execute a régua para preparar os lembretes.",
                "desativar" => "Régua desligada e chave removida.",
                "rodar" => $"{result} novo(s) lembrete(s) na fila. Nenhuma mensagem foi enviada.",
                _ => "Lembrete atualizado. A situação financeira do título foi preservada."
            };
            return LocalRedirect(path);
        }
        catch (InvalidData error)
        {
            StoreError = error.Message;
            return await LoadStoreOfficeAsync(resource,alvo,aviso,ct);
        }
    }
}
