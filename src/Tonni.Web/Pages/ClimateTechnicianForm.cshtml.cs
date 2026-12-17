using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateTechnicianFormModel(ClimateTechnicians service) : ClimateTechnicianPage
{
    [BindProperty] public ClimateTechnicianInput Input { get; set; } =
        new(Guid.NewGuid(), 0, null, null, null, null, null, null, false, null, null, true);
    public ClimateTechnicianEntry? Current { get; private set; }
    public IReadOnlyList<ClimateChoice> Accounts { get; private set; } = [];
    public bool ManageCommission => service.MayManageFinance && Current?.CommissionMode != ClimateCosts.CommissionFixed;
    public string Branch => service.Branch;
    public Guid? Id { get; private set; }
    public string FormPath => Link(Id is Guid id ? $"/{id:D}/editar" : "/novo");
    public string Back => Link(Id is Guid id ? $"/{id:D}" : "");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Current is { } row)
            Input = Input with { Version = row.Version, Name = row.Name, Email = row.Email, Phone = row.Phone,
                Registration = row.Registration, Specialty = row.Specialty, HiredOn = row.HiredOn, AccountId = row.AccountId,
                Active = row.Active, Rate = row.Commission, CommissionVersion = row.CommissionVersion };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos da ficha do técnico.");
            var key = await service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Ficha atualizada." : "Técnico cadastrado.";
            return LocalRedirect(Link($"/{key:D}"));
        }
        catch (InvalidData error) { return HideCpf(error.Message); }
        catch (ConcurrentEdit error) { return HideCpf(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        if (id.HasValue) Current = await service.ReadAsync(id.Value, ct);
        Accounts = await service.AvailableAccountsAsync(Current?.AccountId, ct);
    }

    private IActionResult HideCpf(string message, int status = 400)
    {
        Input = Input with { Cpf = null };
        ModelState.Remove("Input.Cpf");
        return FormError(message, status);
    }
}
