using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateQrEquipmentModel(ClimateQrRequests requests, ProductSession session) : RecordForm
{
    public ClimateQrLabel Label { get; private set; } = null!;
    public string? PublicAddress => Label.Key is string key
        ? session.PublicOrigin + session.Product.Prefix + ClimateQrRequests.PublicPath + "#etiqueta=" + key : null;
    public string Image(string link) => QrLabel.Render(link);
    public string Equipment => $"{Request.PathBase}/equipamentos/{Label.Equipment:D}";

    public async Task OnGetAsync(Guid id, CancellationToken ct) => Label = await requests.LabelAsync(id, ct);

    public async Task<IActionResult> OnPostAsync(Guid id, int version, bool enable, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a operação solicitada.");
        await requests.SetLabelAsync(id, version, enable, ct);
        return Saved("/ClimateQrEquipment", id, enable ? "QR de atendimento emitido." : "QR de atendimento suspenso.");
    }
}
