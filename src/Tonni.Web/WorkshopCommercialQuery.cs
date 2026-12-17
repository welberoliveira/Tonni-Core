using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

public sealed class WorkshopCommercialQuery
{
    [FromQuery(Name = "q")] public string? Search { get; set; }
    [FromQuery(Name = "situacao")] public string? Status { get; set; }
    [FromQuery(Name = "criacao_de")] public DateOnly? CreatedFrom { get; set; }
    [FromQuery(Name = "criacao_ate")] public DateOnly? CreatedTo { get; set; }
    [FromQuery(Name = "periodo_de")] public DateOnly? BusinessFrom { get; set; }
    [FromQuery(Name = "periodo_ate")] public DateOnly? BusinessTo { get; set; }
    [FromQuery(Name = "cidade")] public string? City { get; set; }
    [FromQuery(Name = "ordenar")] public string? Sort { get; set; }
    [FromQuery(Name = "p")] public int? Page { get; set; }

    public WorkshopCommercialFilter ToFilter() => new(Search, Status, CreatedFrom, CreatedTo, BusinessFrom, BusinessTo, City, Sort, Page ?? 1);
}
