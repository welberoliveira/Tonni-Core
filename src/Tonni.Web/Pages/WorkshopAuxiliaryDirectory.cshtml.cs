using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WorkshopAuxiliaryPageModel(WorkshopAuxiliaries service) : RecordForm
{
    protected WorkshopAuxiliaries Auxiliaries { get; } = service;
    public WorkshopAuxiliaryKind Group { get; protected set; } = null!;

    public string Link(string suffix = "", string? kind = null, bool? archived = null, int? page = null) =>
        QueryHelpers.AddQueryString(Request.PathBase + WorkshopAuxiliaries.Path + "/" + (kind ?? Group.Key) + suffix,
            new Dictionary<string, string?>
            {
                ["q"] = kind is null ? Search : null,
                ["arquivados"] = kind is null && (archived ?? Archived) ? "true" : null,
                ["p"] = kind is null && (page ?? PageNumber) is > 1 and int index ? index.ToString(CultureInfo.InvariantCulture) : null
            });
}

public sealed class WorkshopAuxiliaryDirectoryModel(WorkshopAuxiliaries service) : WorkshopAuxiliaryPageModel(service)
{
    public IReadOnlyList<WorkshopAuxiliaryKind> Groups { get; private set; } = [];
    public WorkshopAuxiliaryPage Directory { get; private set; } = null!;
    public string StateAction => QueryHelpers.AddQueryString(Link(), "handler", "Situacao");

    public async Task OnGetAsync([FromRoute] string? tipo, CancellationToken ct) => await LoadAsync(tipo, ct);

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] string tipo, Guid id, bool active, int version, CancellationToken ct)
    {
        Group = Auxiliaries.Require(tipo);
        try
        {
            if (!ModelState.IsValid || id == Guid.Empty || version < 1) throw new InvalidData("Confira a situação do cadastro auxiliar.");
            await Auxiliaries.SetActiveAsync(tipo, id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Cadastro auxiliar restaurado." : "Cadastro auxiliar arquivado.";
            return LocalRedirect(Link());
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(tipo, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
        catch (InvalidData error)
        {
            await LoadAsync(tipo, ct);
            return FormError(error.Message);
        }
    }

    private async Task LoadAsync(string? kind, CancellationToken ct)
    {
        Groups = Auxiliaries.Available();
        Directory = await Auxiliaries.BrowseAsync(kind, Search, Archived, PageNumber ?? 1, ct);
        Group = Directory.Kind;
    }
}
