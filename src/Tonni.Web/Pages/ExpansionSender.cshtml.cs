using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed partial class ExpansionModel
{
    public SenderPanel? Sender { get; private set; }
    public string? SenderError { get; private set; }
    public string? SenderOrigin { get; private set; }
    public Guid? SenderDocument { get; private set; }
    public bool MayShareProposal => services.GetService<Product>() is { } product
        && SenderDomain.Supports(product.Slug) && Resource?.Key == SenderDomain.Source(product.Slug)
        && services.GetRequiredService<Access>() is { CanManageCompany: true } access
        && access.Unit.Can(Permission.Clients) && access.Unit.Can(Permission.Operations);

    private async Task<IActionResult> LoadSenderAsync(ExpansionDirectory directory, Guid? proposal, CancellationToken ct)
    {
        Resource = directory.Resolve(SenderDomain.Key);
        SenderOrigin = SenderDomain.Source(services.GetRequiredService<Product>().Slug);
        SenderDocument = proposal;
        var dns = services.GetRequiredService<ISenderDns>();
        try { Sender = await directory.SenderAsync(proposal, dns, ct); }
        catch (InvalidData error) when (proposal.HasValue)
        {
            SenderError = error.Message;
            Sender = await directory.SenderAsync(null, dns, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostRemetenteAsync(string resource, string modo, Guid? proposta, CancellationToken ct)
    {
        if (resource != SenderDomain.Key || services.GetService<Product>() is not { } product || !SenderDomain.Supports(product.Slug))
            return NotFound();
        var directory = services.GetRequiredService<ExpansionDirectory>();
        var dns = services.GetRequiredService<ISenderDns>();
        try
        {
            var (input, uploads) = await ExpansionForms.ReadAsync(Request, services.GetRequiredService<Access>(), ct);
            if (uploads.Length != 0 || input.Grids?.Count > 0) throw new InvalidData("Formulário inválido.");
            await directory.ChangeSenderAsync(modo, proposta, input, dns, ct);
            TempData["ExpansionNotice"] = modo switch
            {
                "salvar" => "Remetente salvo. Publique o registro TXT para confirmar o domínio.",
                "verificar" => (await directory.SenderAsync(null, dns, ct)).State == SenderDomain.Active
                    ? "Domínio verificado." : "O registro ainda não corresponde. Confira o nome e o valor e aguarde a propagação.",
                "desativar" => "Remetente desativado. A autorização anterior foi invalidada.",
                _ => "Mensagem na fila. Atualize a página para conferir o processamento."
            };
            var query = proposta.HasValue && modo != "enviar" ? "?proposta=" + proposta.Value : "";
            return LocalRedirect(Request.PathBase + "/gestao/" + SenderDomain.Key + query);
        }
        catch (InvalidData error)
        {
            SenderError = error.Message;
            return await LoadSenderAsync(directory, proposta, ct);
        }
    }
}
