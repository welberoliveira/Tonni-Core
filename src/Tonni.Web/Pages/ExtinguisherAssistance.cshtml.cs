using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherAssistanceModel(ExtinguisherAssistanceReport reports, Access access) : PageModel
{
    public AssistanceReport Report { get; private set; } = null!;
    public IReadOnlyList<AllowedUnit> Branches { get; private set; } = [];
    public bool CanOpen => Report.Branch == access.BranchId && access.Unit.Can(Permission.Operations);

    public async Task<IActionResult> OnGetAsync(Guid? filial, string? q, DateOnly? inicio, DateOnly? fim, string? situacao,
        int? p, string? formato, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das assistências.");
        var export = WorkshopManagementReportFiles.Export(formato);
        Report = await reports.ReadAsync(new(filial, q, inicio, fim, situacao), p ?? 1, export, ct);
        if (export)
            return File(WorkshopManagementReportFiles.Assistances(Report, formato!, access.Unit.Company),
                WorkshopManagementReportFiles.ContentType(formato!), "assistencias-extintores." + formato);
        Branches = reports.Units();
        return Page();
    }
}
