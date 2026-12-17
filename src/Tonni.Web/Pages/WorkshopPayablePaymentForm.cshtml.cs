using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopPayablePaymentFormModel(WorkshopPayables service, RentalCashAccounts accounts) : RecordForm
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public DateOnly? PaidOn { get; set; }
    [BindProperty] public string? Amount { get; set; }
    [BindProperty] public string? Method { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public Guid? CashAccountId { get; set; }
    public IReadOnlyList<RentalCashAccountChoice> Accounts { get; private set; } = [];
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    public PayableHeader Header { get; private set; } = null!;
    public PayablePartRow Part { get; private set; } = null!;
    public string Back => WorkshopPayablesModel.Address(Request, $"/{Header.Id:D}", Search, Status, From, To, PageNumber);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, [FromRoute] int number, CancellationToken ct)
    {
        service.Require(manage: true);
        await LoadAsync(id, number, ct);
        if (Part.Balance <= 0) return LocalRedirect(Back);
        Version = Header.Version;
        PaidOn = WorkshopPayables.Today;
        Amount = WorkshopPayableFormModel.UiAmount(Part.Balance);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, [FromRoute] int number, CancellationToken ct)
    {
        service.Require(manage: true);
        await LoadAsync(id, number, ct);
        try
        {
            if (!ModelState.IsValid || !PaidOn.HasValue)
                throw new Tonni.Application.InvalidData("Informe a data e o valor do pagamento.");
            await service.PayAsync(id, number, new(Operation, Version, PaidOn.Value, WorkshopStockModel.ReadQuantity(Amount), Method, Reference, CashAccountId), ct);
            TempData["RegistroSalvo"] = "Pagamento registrado.";
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { Version = Header.Version; return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid id, int number, CancellationToken ct)
    {
        var detail = await service.GetAsync(id, ct);
        Header = detail.Header;
        Part = detail.Parts.SingleOrDefault(row => row.Number == number) ?? throw new MissingRecord();
        if (service.IsRental) Accounts = await accounts.OptionsAsync(false, ct);
    }
}
