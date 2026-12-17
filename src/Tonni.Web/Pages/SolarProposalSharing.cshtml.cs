using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarProposalSharingModel(SolarEngineering engineering, ProductSession session) : RecordForm
{
    public sealed record SharePanel(string Label, int Version, bool CanShare, bool HasLink, DateOnly? ExpiresOn,
        DateTimeOffset? RevokedAt, DateOnly SuggestedExpiry, string Status);

    public SharePanel? Share { get; private set; }
    public bool IsHandover => Request.Path.StartsWithSegments(SolarEngineering.DeliveryPath);
    public string Title => IsHandover ? "Compartilhar termo de entrega" : "Compartilhar proposta";
    public string Back { get; private set; } = "";
    public string? CustomerAddress { get; private set; }
    public string FormAddress => Back + "/compartilhamento";

    public async Task OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Back = DetailAddress(id);
        Share = await ReadShareAsync(id, ct);
        if (Share.Status != "Ativo") return;

        var origin = session.PublicOrigin ?? throw new InvalidOperationException("Configure o endereço público de Energia Solar.");
        try
        {
            var prefix = session.Product.Prefix;
            CustomerAddress = IsHandover
                ? SolarEngineering.HandoverPublicAddress(origin, prefix, await engineering.HandoverShareCodeAsync(id, ct))
                : SolarEngineering.ProposalPublicAddress(origin, prefix, await engineering.ProposalShareCodeAsync(id, ct));
        }
        catch (MissingRecord) { Share = await ReadShareAsync(id, ct); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, int version, string? action, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a ação e a versão do link.");
            if (IsHandover) await engineering.ChangeHandoverShareAsync(id, version, action, ct);
            else await engineering.ChangeProposalShareAsync(id, version, action, ct);
            TempData["RegistroSalvo"] = action == "revogar" ? "Link revogado." : "Link gerado.";
            return LocalRedirect(DetailAddress(id) + "/compartilhamento");
        }
        catch (InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    private string DetailAddress(Guid id) => $"{Request.PathBase}{(IsHandover ? SolarEngineering.DeliveryPath : "/propostas")}/{id:D}";

    private async Task<SharePanel> ReadShareAsync(Guid id, CancellationToken ct)
    {
        if (IsHandover)
        {
            var share = await engineering.HandoverShareAsync(id, ct);
            return new(share.Code, share.Version, share.CanShare, share.HasLink, share.ExpiresOn, share.RevokedAt, share.SuggestedExpiry, share.Status);
        }

        var proposal = await engineering.ProposalShareAsync(id, ct);
        return new($"{proposal.ProposalCode} · revisão {proposal.Revision}", proposal.Version, proposal.CanShare, proposal.HasLink,
            proposal.ExpiresOn, proposal.RevokedAt, proposal.SuggestedExpiry, proposal.Status);
    }
}
