using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalLocationDirectoryModel(RentalLocations locations) : RecordForm
{
    public IReadOnlyList<RentalLocationRow> Rows { get; private set; } = [];
    public RentalLocationRow? Detail { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool HasNext { get; private set; }

    public string Link(Guid? id = null, int? page = null) => DirectoryAddress(Request, RentalLocations.Path, id, Search, page ?? PageNumber, Archived);
    public string Editor(Guid? id = null) => Address(Request, RentalLocations.Path[1..], id, Search, PageNumber, Archived);

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key) Detail = await locations.ReadAsync(key, ct);
        else
        {
            var result = await locations.ListAsync(Search, Archived, Index, 25, ct);
            Rows = result.Rows;
            HasNext = result.HasNext;
        }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a versão do local.");
            await locations.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Local restaurado." : "Local arquivado.";
            return LocalRedirect(DirectoryAddress(Request, RentalLocations.Path, id, Search, PageNumber, !active));
        }
        catch (InvalidData error) { Detail = await locations.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await locations.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }
}
