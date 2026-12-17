using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityTechniciansModel(TeamAdministration team) : PageModel
{
    private const int PageSize = 25;
    public TeamUnit[] Units { get; private set; } = [];
    public IReadOnlyList<SecurityTechnician> Technicians { get; private set; } = [];
    public Guid? Unit { get; private set; }
    public string? Search { get; private set; }
    public string? Situation { get; private set; }
    public int Number { get; private set; }
    public bool HasNext { get; private set; }

    public string ListUrl(int? page = null) => Url.Page("/SecurityTechnicians",
        new { unidade = Unit, q = Search, situacao = Situation, p = page ?? Number })!;

    public async Task OnGetAsync(Guid? unidade, string? q, string? situacao, int? p, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de técnicos.");
        var active = situacao switch
        {
            "Ativo" => true, "Inativo" => (bool?)false, null or "" => null,
            _ => throw new Tonni.Application.InvalidData("Selecione uma situação de vínculo.")
        };
        Unit = unidade;
        Search = q;
        Situation = situacao;
        Number = Math.Clamp(p ?? 1, 1, 10000);
        var rows = await team.SecurityTechniciansAsync(Unit, Search, active, (Number - 1) * PageSize, PageSize + 1, ct);
        Units = team.Units();
        HasNext = rows.Count > PageSize && Number < 10000;
        Technicians = rows.Take(PageSize).ToArray();
    }
}
