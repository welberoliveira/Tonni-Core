using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WorkshopCommercialPageModel : RecordForm
{
    protected abstract string CommercialPath { get; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "criacao_de")] public DateOnly? CreatedFrom { get; set; }
    [BindProperty(SupportsGet = true, Name = "criacao_ate")] public DateOnly? CreatedTo { get; set; }
    [BindProperty(SupportsGet = true, Name = "periodo_de")] public DateOnly? BusinessFrom { get; set; }
    [BindProperty(SupportsGet = true, Name = "periodo_ate")] public DateOnly? BusinessTo { get; set; }
    [BindProperty(SupportsGet = true, Name = "cidade")] public string? City { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordenar")] public string? Sort { get; set; }
    public string DirectoryPath => Request.PathBase + CommercialPath;
    public int PageIndex => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public WorkshopCommercialFilter Filter => new(Search, State, CreatedFrom, CreatedTo, BusinessFrom, BusinessTo, City, Sort, PageIndex);
    public static string? Iso(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string Link(string suffix = "", int? page = null, string? handler = null) => QueryHelpers.AddQueryString(DirectoryPath + suffix,
        new Dictionary<string, string?>
        {
            ["q"] = Search, ["situacao"] = State, ["cidade"] = City, ["ordenar"] = Sort,
            ["criacao_de"] = Iso(CreatedFrom), ["criacao_ate"] = Iso(CreatedTo),
            ["periodo_de"] = Iso(BusinessFrom), ["periodo_ate"] = Iso(BusinessTo),
            ["p"] = (page ?? PageIndex) > 1 ? (page ?? PageIndex).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler
        });
}

public sealed record WorkshopCommercialFiltersView(string Path, WorkshopCommercialFilter Filter, IReadOnlyList<string> States,
    bool ShowLocations, string BusinessLabel, string SearchLabel);
