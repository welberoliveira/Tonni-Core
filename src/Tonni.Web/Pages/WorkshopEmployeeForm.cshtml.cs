using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopEmployeeFormModel(WorkshopEmployees service) : WorkshopEmployeePageModel(service)
{
    [BindProperty] public WorkshopEmployeeInput Input { get; set; } = new(Guid.NewGuid(), 0, null, null);
    [BindProperty] public string? CommissionValue { get; set; }
    public Guid? Id { get; private set; }
    public string? CpfEnding { get; private set; }
    public bool MayManageCommission => EmployeeService.MayReadCommission;
    public string BranchName => EmployeeService.Branch;
    public IReadOnlyList<WorkshopEmployeeAccount> Accounts { get; private set; } = [];
    public string Back => StaffLink(Id is Guid id ? $"/{id:D}" : "");
    public string FormAction => StaffLink(Id is Guid id ? $"/{id:D}/editar" : "/novo");

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (id is not Guid key) { Input = Input with { Technician = Technicians, Seller = Sellers, Job = Sellers ? "Vendas" : null }; return; }
        var row = await EmployeeService.ReadAsync(key, ct, Sellers);
        CpfEnding = row.CpfEnding;
        CommissionValue = row.Commission?.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"));
        Input = new(Guid.Empty, row.Version, row.Name, row.Job, row.Technician, row.City, row.Address, row.Phone, row.AlternatePhone,
            row.Email, Commission: row.Commission, Account: row.Account, Active: row.Active, Seller: row.Seller);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos da ficha.");
            if (Sellers && id.HasValue) await EmployeeService.ReadAsync(id.Value, ct, true);
            if (!HasWorkshopFields && Request.Form.ContainsKey(nameof(CommissionValue)))
                Input = Input with { SetCommission = true, Commission = ReadCommission() };
            var saved = await EmployeeService.SaveAsync(id, Sellers ? Input with { Seller = true } : Input, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Ficha atualizada." : "Ficha cadastrada.";
            return LocalRedirect(StaffLink($"/{saved:D}"));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private decimal? ReadCommission()
    {
        var value = CommissionValue?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (!decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var rate))
            throw new InvalidData("Informe um percentual de 0 a 100 com até duas casas decimais.");
        return rate;
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        RequireEmployeePage();
        Id = id;
        Accounts = await EmployeeService.AvailableAccountsAsync(id, ct);
    }
}
