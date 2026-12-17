using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(32768)]
public sealed class ExperimentModel(IServiceProvider services) : PageModel
{
    public Product Product => services.GetRequiredService<Product>();
    public TrialConfiguration Options => services.GetRequiredService<TrialConfiguration>();
    private bool Open => services.GetService<TrialConfiguration>()?.Enabled==true;
    public string Stage { get; private set; }="cadastro";
    public string? Error { get; private set; }
    public string? Ticket { get; private set; }
    public TrialRequest Data { get; private set; }=new("","","","","","Essencial");
    public IActionResult OnGet(string? etapa,string? plano)
    {
        if (!Open) return NotFound();
        if (etapa=="confirmar") Stage="confirmar";
        if (ExpansionSubscriptions.ValidPlan(plano)) Data=Data with {Plan=plano!};
        return Page();
    }

    public async Task<IActionResult> OnPostSolicitarAsync(string? nome,string? empresa,string? email,string? telefone,
        string? documento,string? plano,string? aceito,CancellationToken ct)
    {
        if (!Open) return NotFound();
        Data=new(nome??"",empresa??"",email??"",telefone??"",documento??"",plano??"");
        try
        {
            if (aceito!="sim") throw new InvalidData("Leia e aceite as condições da avaliação.");
            Data=ExpansionTrials.Validate(Product.Slug,Data);
            var origin=services.GetRequiredService<ProductSession>().PublicOrigin!;
            if (!await services.GetRequiredService<LocalAuthentication>().AllowTrialAsync(Data.Email,
                HttpContext.Connection.RemoteIpAddress?.ToString()??"local",ct))
                throw new InvalidData("Aguarde alguns minutos antes de reenviar a solicitação.");
            await services.GetRequiredService<ExpansionTrials>().RequestAsync(Data,new Uri(origin),ct);
            Stage="enviado";
        }
        catch (InvalidData invalid) { Error=invalid.Message; }
        return Page();
    }

    public async Task<IActionResult> OnPostConfirmarAsync(string? codigo,string? acao,string? senha,string? confirmar,
        string? aceito,CancellationToken ct)
    {
        if (!Open) return NotFound();
        Stage="invalido";
        try
        {
            var trials=services.GetRequiredService<ExpansionTrials>();
            Data=trials.Review(codigo).Details;
            Ticket=codigo;
            Stage="revisar";
            if (acao=="ativar")
            {
                await trials.ActivateAsync(codigo,senha,confirmar,aceito=="sim",ct);
                Ticket=null;
                Stage="ativado";
            }
        }
        catch (InvalidData invalid) { Error=invalid.Message; }
        return Page();
    }
}
