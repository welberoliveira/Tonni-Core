using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WorkflowGuideModel(Product product, Access access, WorkService work) : PageModel
{
    public Product Product => product;
    public IReadOnlyList<WorkSummary> Recent { get; private set; } = [];
    public IReadOnlyList<Stage> Stages { get; private set; } = [];
    public RentalHelpResults? RentalHelp { get; private set; }
    public string StartPath => product.Slug == "locacao" && RentalWorkflowHelp.CanOpenRental(access)
        ? RentalOperationsDirectory.Path + "/nova" : "/ordens/novo";

    public async Task OnGetAsync(string? q, string? grupo, CancellationToken ct)
    {
        access.Require(Permission.Operations);
        Stages = (await work.CurrentStagesAsync(ct)).Where(stage => WorkService.CanViewStage(access.Unit, stage)).ToArray();
        Recent = await work.ListAsync(null, 0, 8, ct);
        if (product.Slug == "locacao") RentalHelp = RentalWorkflowHelp.Find(access, q, grupo);
    }
}
