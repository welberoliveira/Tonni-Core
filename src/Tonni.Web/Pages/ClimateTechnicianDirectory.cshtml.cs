using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class ClimateTechnicianPage : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int? Size { get; set; }
    public string Root => Request.PathBase + ClimateTechnicians.Path;
    public string Link(string suffix = "", string? state = null, int? page = null) =>
        QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
        {
            ["q"] = Search,
            ["situacao"] = state ?? State,
            ["tamanho"] = Size?.ToString(CultureInfo.InvariantCulture),
            ["p"] = (page ?? PageNumber) is > 1 and int index ? index.ToString(CultureInfo.InvariantCulture) : null
        });

    public static string Amount(ClimateTechnicianEntry entry)
    {
        if (entry.Commission is not decimal amount) return "—";
        return entry.CommissionMode == ClimateCosts.CommissionFixed ? amount.ToString("C2", CultureInfo.GetCultureInfo("pt-BR"))
            : amount.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")) + "%";
    }
}

public sealed class ClimateTechnicianDirectoryModel(ClimateTechnicians service, TeamAdministration team) : ClimateTechnicianPage
{
    public ClimateTechnicianDirectory? Directory { get; private set; }
    public ClimateTechnicianEntry? Detail { get; private set; }
    public bool MayManage => service.MayManage;
    public bool MayReadFinance => service.MayReadFinance;
    public string Branch => service.Branch;
    public string? MembershipLink => Detail?.MembershipId is Guid id && Detail.AccountId != team.CurrentUser && MayManage
        && (Detail.AccessStatus != "Perfil alterado" || team.MayManageRoles())
        ? Request.PathBase + $"/permissoes/{id:D}/editar" : null;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.Require();
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da lista.");
        if (id is Guid key) Detail = await service.ReadAsync(key, ct);
        else
        {
            Directory = await service.DirectoryAsync(Search, State, PageNumber ?? 1, Size ?? 30, ct);
            State = Directory.State;
            PageNumber = Directory.Page;
        }
        return Page();
    }
}
