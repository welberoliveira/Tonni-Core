using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateClosingFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid? Client { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid[] Orders { get; set; } = [];
    public string? Amount { get; set; }
    public DateOnly? Due { get; set; }
    public string? Description { get; set; }
}

[ValidateRecordFormContext]
public sealed class ClimateClosingPageModel(ClimateBilling billing) : ClimateBillPage(billing)
{
    [BindProperty] public ClimateClosingFields Input { get; set; } = new();
    public ClimateClosingOptions Options { get; private set; } = new([], null, null, [], false);
    public string ClosingAddress => $"{Request.PathBase}{ClimateBilling.ClosingPath}";
    private DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);

    public string Preset(string period) => QueryHelpers.AddQueryString(ClosingAddress, new Dictionary<string, string?>
    {
        ["periodo"] = period, ["cliente"] = Input.Client?.ToString("D")
    });

    public async Task<IActionResult> OnGetAsync(Guid? cliente, Guid[]? selecionada, string? periodo, DateOnly? inicio, DateOnly? fim,
        CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira o cliente e o período de conclusão.");
        var month = new DateOnly(Today.Year, Today.Month, 1);
        (DateOnly? from, DateOnly? to) = periodo switch
        {
            "atual" => (month, month.AddMonths(1).AddDays(-1)),
            "passado" => (month.AddMonths(-1), month.AddDays(-1)),
            "qualquer" => (null, null),
            "personalizado" => (inicio, fim),
            null when inicio.HasValue || fim.HasValue => (inicio, fim),
            null => (month, month.AddMonths(1).AddDays(-1)),
            _ => throw new InvalidData("Selecione um período de conclusão válido.")
        };
        Input = new() { Client = cliente, From = from, To = to, Due = Today };
        var selected = selecionada ?? [];
        Options = await Service.ClosingOptionsAsync(cliente, from, to, ct, selected);
        var ready = Options.Orders.Where(row => selected.Contains(row.Id)).ToArray();
        Input.Orders = ready.Select(row => row.Id).ToArray();
        if (ready.Length > 0) Input.Amount = ready.Sum(row => row.Amount).ToString("0.00", Pt);
        return ready.Length == selected.Length ? Page() : FormError("Uma ou mais ordens não estão mais disponíveis para fechamento.", 409);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || Input.Client is not Guid client || Input.Due is not DateOnly due)
                throw new InvalidData("Confira o cliente, as ordens, o valor e o vencimento.");
            var id = await Service.CloseOrdersAsync(new(Input.Operation, client, Input.From, Input.To,
                Input.Orders, ReadAmount(Input.Amount), due, Input.Description), ct);
            TempData["RegistroSalvo"] = "Fechamento registrado.";
            return LocalRedirect($"{Request.PathBase}/recebimentos/{id:D}");
        }
        catch (InvalidData error) { return await ReopenAsync(error.Message, StatusCodes.Status400BadRequest, ct); }
        catch (ConcurrentEdit error) { return await ReopenAsync(error.Message, StatusCodes.Status409Conflict, ct); }
    }

    private async Task<IActionResult> ReopenAsync(string message, int status, CancellationToken ct)
    {
        try { Options = await Service.ClosingOptionsAsync(Input.Client, Input.From, Input.To, ct, Input.Orders); }
        catch (InvalidData)
        {
            Options = await Service.ClosingOptionsAsync(null, null, null, ct);
            return FormError(message, status);
        }

        var remaining = Options.Orders.Where(row => Input.Orders.Contains(row.Id)).ToArray();
        if (remaining.Length != Input.Orders.Length)
        {
            Input.Orders = remaining.Select(row => row.Id).ToArray();
            Input.Amount = remaining.Length == 0 ? null : remaining.Sum(row => row.Amount).ToString("0.00", Pt);
            ModelState.Remove($"{nameof(Input)}.{nameof(ClimateClosingFields.Amount)}");
            if (remaining.Length > 0) message += " Confira o novo valor sugerido antes de fechar a cobrança.";
        }

        return FormError(message, status);
    }

    public static string Cents(decimal amount) => (amount * 100).ToString("0", CultureInfo.InvariantCulture);
}
