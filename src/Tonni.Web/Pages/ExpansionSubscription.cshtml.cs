using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ExpansionSubscriptionModel(IServiceProvider services) : PageModel
{
    public Product Product => services.GetRequiredService<Product>();
    public Access Access => services.GetRequiredService<Access>();
    public TrialConfiguration Options => services.GetRequiredService<TrialConfiguration>();
    public SubscriptionView Plan { get; private set; }=null!;
    public SubscriptionQuote? Quote { get; private set; }
    public string Selected { get; private set; }="";
    public int Units { get; private set; }
    public async Task<IActionResult> OnGetAsync(string? plano,int? clientes,CancellationToken ct)
    {
        if (services.GetService<ExpansionSubscriptions>() is not {} service) return NotFound();
        Plan=await service.ViewAsync(ct);
        Selected=plano??(Plan.Plan=="" ? "Essencial" : Plan.Plan);
        Units=Product.Slug=="contabilidade" ? clientes??Plan.Units : 1;
        if (!ModelState.IsValid) throw new InvalidData("Confira o número de clientes.");
        Quote=Options.Rates.Calculate(Selected,Units);
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(Guid empresa,Guid filial,int versao,Guid operacao,string comando,
        string? escolha,string? confirmar,CancellationToken ct)
    {
        if (services.GetService<ExpansionSubscriptions>() is not {} service) return NotFound();
        if (!ModelState.IsValid) throw new InvalidData("Confira os dados da solicitação.");
        await service.ChangeAsync(empresa,filial,versao,operacao,comando,escolha,confirmar=="sim",ct);
        TempData["PlanNotice"]=comando=="pagamento" ? "Preferência salva." : comando=="retirar" ?
            "Solicitação retirada." : "Solicitação registrada para análise. Nenhuma cobrança ou alteração contratual foi realizada.";
        return LocalRedirect(Product.Prefix+"/assinatura");
    }
}
