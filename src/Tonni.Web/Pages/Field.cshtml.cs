using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;
namespace Tonni.Web.Pages;
public sealed class FieldModel(Access access, Product product, AppearanceService appearance) : PageModel
{
    public Product Product => product;
    public AppearanceView Theme { get; private set; } = AppearanceService.Default(product);
    public string ContextKey => $"{product.Slug}/{access.User.Id}/{access.CompanyId}/{access.BranchId}";
    public string Title { get; private set; } = "";
    public string Branch => access.Unit.Branch;
    public async Task OnGetAsync(string? vista, CancellationToken ct)
    {
        if (product.Slug == "climatizacao") ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersEdit);
        else access.Require(Permission.Operations);
        Theme = await appearance.ReadAsync(ct);
        Title = FieldScreens.Links.FirstOrDefault(link => link.Path == "/campo/" + vista)?.Label ?? Theme.FieldName;
    }
}
