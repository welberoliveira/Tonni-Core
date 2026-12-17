using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed record ClimateScreenPinControl(NavigationLink Link, bool Pinned, int Version, string ReturnTo, bool Compact = false);

public sealed class ScreenMapModel(Product product, Access access, AppearanceService appearance, WorkService work, ClimateScreenPins pins) : PageModel
{
    public IReadOnlyList<NavigationGroup> Groups { get; private set; } = [];
    public string Prefix => product.Prefix;
    public ClimateScreenPinView? Pins { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Groups = await Navigation.CurrentAsync(product, access, appearance, work, ct);
        if (product.Slug == "climatizacao")
        {
            Groups = Navigation.WithClimateShortcuts(Groups, access.Unit);
            Pins = await pins.ReadAsync(Navigation.LinksByPath(Groups).Keys, ct);
        }
    }

    public async Task<IActionResult> OnPostFixarAsync(string? tela, bool fixada, int versao, string? voltar, CancellationToken ct)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a tela e a revisão do menu.");
        var groups = await Navigation.CurrentAsync(product, access, appearance, work, ct);
        var links = Navigation.LinksByPath(Navigation.WithClimateShortcuts(groups, access.Unit));
        await pins.SaveAsync(new(tela, fixada, versao), links.Keys, ct);

        var target = Prefix + tela;
        if (voltar is not null && Url.IsLocalUrl(voltar))
        {
            var returnPath = voltar.Split('?', 2)[0];
            if (returnPath == target || returnPath == Prefix + "/mapa") return LocalRedirect(voltar);
        }
        return LocalRedirect(target);
    }
}
