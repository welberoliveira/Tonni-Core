using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalCashAccountDirectoryModel(RentalCashAccounts accounts) : RecordForm
{
    public IReadOnlyList<RentalCashAccountRow> Rows { get; private set; } = [];
    public RentalCashAccountRow? Detail { get; private set; }
    public bool MayManage => accounts.MayManage;
    public string DirectoryPath => Request.PathBase + RentalCashAccounts.Path;
    public string Journal(Guid id) => $"{Request.PathBase}/financeiro?conta={id:D}";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid account) Detail = await accounts.ReadAsync(account, ct);
        else Rows = await accounts.ListAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a versão da conta.");
            await accounts.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Conta restaurada." : "Conta arquivada.";
            return LocalRedirect($"{DirectoryPath}/{id:D}");
        }
        catch (InvalidData error) { Detail = await accounts.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await accounts.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }
}
