using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopReceivablePaymentFormModel(WorkshopReceivables service, ReceivablePix pixCharges, RentalCashAccounts accounts) : WorkshopReceivablePage
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public DateOnly? ReceivedOn { get; set; }
    [BindProperty] public string? Amount { get; set; }
    [BindProperty] public string? Method { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public Guid? CashAccountId { get; set; }
    public IReadOnlyList<RentalCashAccountChoice> Accounts { get; private set; } = [];
    public ReceivableRow Record { get; private set; } = null!;
    public ReceivablePartRow Part { get; private set; } = null!;
    public int PartCount { get; private set; }
    public bool HasPreview => service.HasPaymentPreview;
    public ReceivablePaymentPreview? Preview { get; private set; }
    public string Back => Link($"/{Record.Id:D}");
    public string SubmitTo => PartCount == 1 ? Link($"/{Record.Id:D}/baixar") : Link($"/{Record.Id:D}/parcelas/{Part.Number}/baixar");
    public string PreviewAddress => Link(PartCount == 1 ? $"/{Record.Id:D}/baixar" : $"/{Record.Id:D}/parcelas/{Part.Number}/baixar", handler: "Prever");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, [FromRoute] int? number, Guid? pix, CancellationToken ct)
    {
        service.Require(manage: true);
        if (!await LoadAsync(id, number, ct)) return LocalRedirect(Back + "#parcelas");
        var balance = Part.Charges?.Total ?? Part.Balance;
        if (balance <= 0) return LocalRedirect(Back + "#parcelas");
        Version = Record.Version;
        ReceivedOn = WorkshopPayables.Today;
        Amount = WorkshopPayableFormModel.UiAmount(balance);
        if (WorkshopPayables.Methods.Contains(Record.ExpectedMethod)) Method = Record.ExpectedMethod;
        if (pix is Guid charge)
        {
            Method = ReceivablePix.Method;
            Reference = await pixCharges.ReceiptReferenceAsync(id, Part.Number, charge, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, [FromRoute] int? number, CancellationToken ct)
    {
        service.Require(manage: true);
        try
        {
            await service.ReceiveAsync(id, PaymentInput(number), ct);
            TempData["RegistroSalvo"] = "Recebimento registrado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            if (!await LoadAsync(id, number, ct)) return LocalRedirect(Back + "#parcelas");
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            if (!await LoadAsync(id, number, ct)) return LocalRedirect(Back + "#parcelas");
            Version = Record.Version;
            return FormError(error.Message, 409);
        }
    }

    public async Task<IActionResult> OnPostPreverAsync([FromRoute] Guid id, [FromRoute] int? number, CancellationToken ct)
    {
        service.Require(manage: true);
        if (!HasPreview) return NotFound();
        if (!await LoadAsync(id, number, ct)) return LocalRedirect(Back + "#parcelas");
        try
        {
            Preview = await service.PreviewPaymentAsync(id, PaymentInput(number), ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { Version = Record.Version; return FormError(error.Message, 409); }
    }

    private ReceivablePaymentInput PaymentInput(int? number)
    {
        if (!ModelState.IsValid || !ReceivedOn.HasValue || Operation == Guid.Empty)
            throw new Tonni.Application.InvalidData("Confira a data e os dados do recebimento.");
        return new(Operation, Version, ReceivedOn.Value, WorkshopStockModel.ReadQuantity(Amount), Method, Reference, number, CashAccountId);
    }

    private async Task<bool> LoadAsync(Guid id, int? number, CancellationToken ct)
    {
        var detail = await service.GetAsync(id, ct);
        Record = detail.Header;
        PartCount = detail.Parts.Count;
        if (!number.HasValue && PartCount != 1) return false;
        Part = detail.Parts.SingleOrDefault(part => part.Number == (number ?? 1)) ?? throw new MissingRecord();
        if (service.IsRental) Accounts = await accounts.OptionsAsync(false, ct);
        return true;
    }
}
