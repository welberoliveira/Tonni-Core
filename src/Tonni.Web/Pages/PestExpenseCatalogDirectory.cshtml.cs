using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestExpenseCatalogPage(PestExpenseCatalog catalog) : RecordForm
{
    protected PestExpenseCatalog Catalog { get; } = catalog;
    public string Resource { get; private set; } = "";
    public bool Supplier => Resource == PestExpenseCatalog.Suppliers;
    public string ResourceTitle => Supplier ? "Fornecedores" : "Categorias de despesas";
    public string NewTitle => Supplier ? "Novo fornecedor" : "Nova categoria de despesa";
    public string EditTitle => Supplier ? "Editar fornecedor" : "Editar categoria de despesa";
    public string Root => Request.PathBase + PestExpenseCatalog.Path(Resource);
    public string Payables => Request.PathBase + "/financeiro";
    public string Link(Guid? id = null, bool? archived = null, int? page = null) =>
        DirectoryAddress(Request, PestExpenseCatalog.Path(Resource), id, Search, page ?? PageNumber, archived ?? Archived);
    public string Form(Guid? id = null) =>
        Address(Request, PestExpenseCatalog.Path(Resource).TrimStart('/'), id, Search, PageNumber, Archived);

    protected void Open(string resource, bool manage = false)
    {
        Catalog.Require(resource, manage);
        Resource = resource;
    }
}

[ValidateRecordFormContext]
public sealed class PestExpenseCatalogDirectoryModel(PestExpenseCatalog catalog) : PestExpenseCatalogPage(catalog)
{
    public PestExpenseReferenceRow? Detail { get; private set; }
    public PestExpenseReferencePage? Items { get; private set; }
    public bool CanManage => Catalog.CanManage;
    public int PageIndex => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string PayablesFor(Guid id) => QueryHelpers.AddQueryString(Payables, Supplier ? "fornecedor" : "categoria", id.ToString("D"));

    public async Task<IActionResult> OnGetAsync([FromRoute] string resource, [FromRoute] Guid? id, CancellationToken ct)
    {
        Open(resource);
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros do cadastro financeiro.");
        if (id is Guid key) Detail = await Catalog.ReadAsync(Resource, key, ct);
        else Items = await Catalog.ListAsync(Resource, Search, Archived, PageIndex, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] string resource, [FromRoute] Guid id, int version, bool active,
        CancellationToken ct)
    {
        Open(resource, true);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a versão do cadastro.");
            await Catalog.SetActiveAsync(Resource, id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Cadastro restaurado." : "Cadastro arquivado.";
            return LocalRedirect(Link(id, !active));
        }
        catch (Exception error) when (error is InvalidData or ConcurrentEdit)
        {
            Detail = await Catalog.ReadAsync(Resource, id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
}
