using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstDeviationCategoriesModel(SstDeviationConfiguration service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "principal")] public Guid? Parent { get; set; }
    [BindProperty] public SstDeviationCategoryInput Input { get; set; } = new(Guid.Empty, null);
    public SstDeviationCategoryRow? Item { get; private set; }
    public SstDeviationCategoryRow[] Parents { get; private set; } = [];
    public SstDeviationCategoryRow[] Rows { get; private set; } = [];
    public bool IsForm => Item is not null || Request.Path.Value?.EndsWith("/novo", StringComparison.OrdinalIgnoreCase) == true;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string BasePath => $"{Request.PathBase}{SstDeviationConfiguration.CategoriesPath}";
    public string Address(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
    {
        ["q"] = Search, ["arquivados"] = Archived ? "true" : null, ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString() : null
    });
    public string FormPath => Item is null ? Address("/novo") : Address($"/{Item.Record.Id:D}/editar");
    public string ChildPath(Guid parent) => QueryHelpers.AddQueryString(Address("/novo"), "principal", parent.ToString("D"));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.RequireAdmin();
        Response.Headers.CacheControl = "no-store";
        if (!ModelState.IsValid) return FormError("Confira os filtros das categorias.");
        await LoadAsync(id, ct);
        if (IsForm)
        {
            if (Parent.HasValue && Item is null && !Parents.Any(row => row.Record.Id == Parent)) throw new MissingRecord();
            Input = Item is { } existing
                ? new(Guid.NewGuid(), existing.Record.Name, existing.Record.ParentId, existing.Record.Version)
                : new(Guid.NewGuid(), null, Parent);
        }
        else Rows = await service.CategoryListAsync(Search, Archived, Index, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.RequireAdmin();
        await LoadAsync(id, ct);
        try
        {
            if (!IsForm || !ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da categoria.");
            var saved = await service.SaveCategoryAsync(id, Input, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Categoria atualizada." : "Categoria cadastrada.";
            return LocalRedirect(Address($"/{saved:D}/editar"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação da categoria.");
            await service.SetCategoryActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Categoria restaurada." : "Categoria arquivada.";
            return LocalRedirect(Address($"/{id:D}/editar"));
        }
        catch (Tonni.Application.InvalidData error) { return await ShowErrorAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ShowErrorAsync(id, error.Message, 409, ct); }
    }

    private async Task<IActionResult> ShowErrorAsync(Guid id, string message, int status, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Input = new(Guid.NewGuid(), Item!.Record.Name, Item.Record.ParentId, Item.Record.Version);
        return FormError(message, status);
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (id.HasValue) Item = await service.CategoryAsync(id.Value, ct);
        if (IsForm) Parents = (await service.CategoryOptionsAsync(Item?.Record.ParentId, ct)).Where(row => row.Record.ParentId is null).ToArray();
    }
}
