using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalAccountClosureModel(RentalAccountClosure closure, Access access) : RecordForm
{
    [BindProperty] public RentalClosureContext Input { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty, null);
    [BindProperty] public RentalClosureWithdrawal Withdrawal { get; set; } = new(Guid.Empty, Guid.Empty, Guid.Empty, 0);
    public RentalClosureStatus Status { get; private set; } = null!;
    public string BasePath => Request.PathBase + RentalAccountClosure.Path;
    public string Company => access.Unit.Company;
    public bool ShowPlan => RentalPlanPortal.CanRead(access.Unit);

    public static string LocalTime(DateTimeOffset value) => value.ToOffset(TimeSpan.FromHours(-3))
        .ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.GetCultureInfo("pt-BR"));

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSolicitarAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do pedido.");
            await closure.RequestAsync(Input, ct);
            TempData["RegistroSalvo"] = "Pedido de encerramento registrado.";
            return LocalRedirect(BasePath);
        }
        catch (Exception error) when (error is InvalidData or ConcurrentEdit)
        {
            ModelState.Clear();
            await LoadAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    public async Task<IActionResult> OnPostDesistirAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a identificação do pedido.");
            await closure.WithdrawAsync(Withdrawal, ct);
            TempData["RegistroSalvo"] = "Desistência registrada. A conta seguirá ativa.";
            return LocalRedirect(BasePath);
        }
        catch (Exception error) when (error is InvalidData or ConcurrentEdit)
        {
            ModelState.Clear();
            await LoadAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Status = await closure.ReadAsync(ct);
        Input = new(access.CompanyId, access.BranchId, Guid.NewGuid(), null);
        if (Status.Pending is { } pending)
            Withdrawal = new(access.CompanyId, access.BranchId, pending.Id, pending.Version);
    }
}
