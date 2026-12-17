using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed record SstOccupationalRolesPanel(IReadOnlyList<SstOccupationalRole> Roles, bool Expanded);

public sealed class SstOccupationalOverviewModel(SstStructure service, Access access) : RecordForm
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public bool IsMap { get; private set; }
    public SstOccupationalFilter Filter { get; private set; } = new(null, null, null, null);
    public SstOccupationalOptions Options { get; private set; } = new([], [], [], []);
    public SstOccupationalView? Results { get; private set; }
    public bool MayExport => service.MayExportOccupationalStructure;
    public bool MayReadClient => access.Unit.Can(Permission.Clients);
    public string Title => IsMap ? "Mapa ocupacional" : "Árvore ocupacional";

    public string Link(bool map, string? handler = null) => QueryHelpers.AddQueryString(
        Request.PathBase + (map ? SstStructure.MapPath : SstStructure.TreePath), new Dictionary<string, string?>
        {
            ["grupo"] = Filter.Group, ["empregador"] = Filter.Employer?.ToString("D"), ["estabelecimento"] = Filter.Site?.ToString("D"),
            ["ambienteExterno"] = Filter.ExternalEnvironment?.ToString("D"), ["handler"] = handler
        });

    public async Task<IActionResult> OnGetAsync([FromRoute] string visao, string? grupo, Guid? empregador, Guid? estabelecimento,
        Guid? ambienteExterno, bool? opcoes, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da estrutura ocupacional.");
        IsMap = visao == "mapa";
        Filter = new(grupo, empregador, estabelecimento, ambienteExterno);
        Options = await service.OccupationalOptionsAsync(Filter, ct);
        if (opcoes != true && empregador.HasValue && estabelecimento.HasValue) Results = await service.OccupationalViewAsync(Filter, false, ct);
        return Page();
    }

    public async Task<IActionResult> OnGetDadosAsync(string? grupo, Guid? empregador, Guid? estabelecimento, Guid? ambienteExterno, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da estrutura ocupacional.");
        var view = await service.OccupationalViewAsync(new(grupo, empregador, estabelecimento, ambienteExterno), true, ct);
        return File(JsonSerializer.SerializeToUtf8Bytes(view, JsonOptions), "application/json; charset=utf-8", "estrutura-ocupacional.json");
    }
}
