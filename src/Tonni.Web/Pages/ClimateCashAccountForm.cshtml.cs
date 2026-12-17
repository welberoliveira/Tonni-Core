using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class ClimateCashAccountFormModel(ClimateCashAccounts accounts) : RecordForm
{
    [BindProperty] public Guid Operation { get; set; } = Guid.NewGuid();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Name { get; set; }
    [BindProperty] public string? Kind { get; set; }
    [BindProperty] public DateOnly? OpeningOn { get; set; }
    [BindProperty] public string? OpeningBalance { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? Return { get; set; }

    public Guid? Id { get; private set; }
    public string Title => Id.HasValue ? "Editar conta" : "Nova conta";
    private string DirectoryPath => Request.PathBase + ClimateCashAccounts.Path;
    public string FormPath => Id is Guid key ? $"{DirectoryPath}/{key:D}/editar" : DirectoryPath + "/nova";
    public string Back => Id is Guid id ? $"{DirectoryPath}/{id:D}" : ReceiptReturn ?? DirectoryPath;
    private string? ReceiptReturn => LocalReturn(Return, "/recebimentos");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        accounts.Require(true);
        Id = id;
        if (id.HasValue)
        {
            if (id == Guid.Empty) throw new MissingRecord();
            var row = (await accounts.StatementAsync(id.Value, new(null, null), false, ct)).Account;
            Name = row.Name;
            Kind = row.Kind;
            OpeningOn = row.OpeningOn;
            OpeningBalance = row.OpeningBalance.ToString("0.00", ClimateBillPage.Pt);
            Version = row.Version;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        accounts.Require(true);
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da conta.");
            var key = await accounts.SaveAsync(id, new(Operation, Version, Name, Kind, OpeningOn, ReadBalance()), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Conta atualizada." : "Conta cadastrada.";
            return LocalRedirect(id is null && ReceiptReturn is string returnTo
                ? QueryHelpers.AddQueryString(returnTo, "conta", key.ToString("D")) : $"{DirectoryPath}/{key:D}");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private decimal ReadBalance()
    {
        if (string.IsNullOrWhiteSpace(OpeningBalance)) return 0;
        if (OpeningBalance.Length <= 17 && decimal.TryParse(OpeningBalance.Trim().Replace(',', '.'),
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
            return value;
        throw new InvalidData("Informe o saldo inicial em reais.");
    }
}
