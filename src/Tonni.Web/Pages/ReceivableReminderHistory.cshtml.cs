using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ReceivableReminderHistoryModel(ReceivableReminders reminders) : PageModel
{
    public ReceivableReminderHistory History { get; private set; } = new([], 1, false);
    public Guid? Charge { get; private set; }
    public string? Status { get; private set; }
    public bool MayManage => reminders.MayManage;
    public string Root => Request.PathBase + ReceivableReminders.Path;
    public string Address(int page = 1) => QueryHelpers.AddQueryString(Root + "/historico", new Dictionary<string, string?>
    {
        ["cobranca"] = Charge?.ToString("D"), ["situacao"] = Status,
        ["p"] = page > 1 ? page.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
    });

    public async Task OnGetAsync(Guid? cobranca, string? situacao, int? p, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros dos avisos de cobrança.");
        Charge = cobranca;
        Status = situacao;
        History = await reminders.HistoryAsync(cobranca, situacao, p ?? 1, ct);
    }
}
