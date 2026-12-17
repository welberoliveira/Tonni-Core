using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class WorkshopReceivables
{
    internal static Guid AddSstMonthlyCharge(TonniDb db, SstProjectMonth source, string name, string contract, DateOnly due)
    {
        var title = new WorkshopReceivable
        {
            CompanyId = source.CompanyId, BranchId = source.BranchId, ClientUnitId = source.ClientUnitId,
            ClientName = name, Description = $"{SstProjectProduction.BillingLabel} · {source.Period:MM/yyyy}",
            Reference = $"{contract} · {source.Period:MM/yyyy}", IssuedOn = SstTrainings.Today,
            DueOn = due, Amount = source.MonthlyFee!.Value
        };
        db.WorkshopReceivables.Add(title);
        db.WorkshopReceivableParts.Add(NewPart(title, 1, new(due, title.Amount)));
        return title.Id;
    }

    internal static Guid AddSstEncounterCharge(TonniDb db, SstEncounter encounter, Guid customer, string name, DateOnly due, decimal amount, string method)
    {
        var today = WorkshopPayables.Today;
        var code = RecordCode.Format(encounter.Number, SstEncounters.Prefix);
        var description = $"Atendimento de SST · {code}";
        ValidateCharge(new(customer, description, code, method, today, due, amount));
        var title = new WorkshopReceivable
        {
            CompanyId = encounter.CompanyId, BranchId = encounter.BranchId, ClientUnitId = customer,
            ClientName = name, Description = description, Reference = code, ExpectedMethod = method,
            IssuedOn = today, DueOn = due, Amount = amount
        };
        db.WorkshopReceivables.Add(title);
        db.WorkshopReceivableParts.Add(NewPart(title, 1, new(due, amount)));
        return title.Id;
    }

    private async Task<Dictionary<Guid, SstProjectMonthReference>> SstReferencesAsync(Guid[] ids, CancellationToken ct)
    {
        if (!IsSst || ids.Length == 0) return [];
        var rows = await (from month in db.SstProjectMonths.AsNoTracking()
                          join project in db.SstProjects.AsNoTracking() on month.ProjectId equals project.Id
                          where month.CompanyId == Company && month.BranchId == Branch
                              && project.CompanyId == Company && project.BranchId == Branch && month.ReceivableId != null
                              && ids.Contains(month.ReceivableId.Value)
                          select new { month.ReceivableId, month.ProjectId, project.Number, month.Period }).ToArrayAsync(ct);
        return rows.ToDictionary(row => row.ReceivableId!.Value,
            row => new SstProjectMonthReference(row.ProjectId, SstProjectProduction.Code(row.Number), row.Period));
    }
}
