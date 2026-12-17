using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstRelationshipPage(SstRelationships service, string resource) : RecordForm
{
    protected SstRelationships Service { get; } = service;
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    public IReadOnlyList<SstEmployerChoice> Employers { get; protected set; } = [];
    public bool Administrator => Service.Administrator;
    public string BasePath => $"{Request.PathBase}/{resource}";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool HasNext { get; protected set; }

    protected virtual void AddFilters(Dictionary<string, string?> filters) { }

    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? file = null,
        (string Name, string? Value)? displayFilter = null)
    {
        var query = new Dictionary<string, string?>
        {
            ["q"] = Search, ["empregador"] = Employer?.ToString("D"), ["arquivados"] = Archived ? "true" : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["arquivo"] = file?.ToString("D")
        };
        AddFilters(query);
        if (displayFilter is { } filter) query[filter.Name] = filter.Value;
        return QueryHelpers.AddQueryString(BasePath + suffix, query);
    }
}

public abstract class SstProfessionalPage(SstRelationships service) : SstRelationshipPage(service, "profissionais")
{
    [BindProperty(SupportsGet = true, Name = "categoria")] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "credencial")] public string? Credential { get; set; }
    [BindProperty(SupportsGet = true, Name = "vencidos")] public bool Expired { get; set; }
    [BindProperty(SupportsGet = true, Name = "visao")] public string? ViewName { get; set; }
    [BindProperty(SupportsGet = true, Name = "apresentacao")] public string? Presentation { get; set; }
    public bool CardsView => Presentation == "cartoes";
    public bool HealthView => ViewName == SstRelationships.HealthView;
    public bool InstructorView => ViewName == SstRelationships.InstructorsView;
    public IReadOnlyList<string> Categories => HealthView ? SstRelationships.HealthCategories : SstRelationships.Categories;

    protected override void AddFilters(Dictionary<string, string?> filters)
    {
        filters["categoria"] = Category;
        filters["credencial"] = Credential;
        filters["vencidos"] = Expired ? "true" : null;
        filters["visao"] = ViewName;
        filters["apresentacao"] = CardsView ? "cartoes" : null;
    }
}

public abstract class SstProjectPageModel(SstRelationships service) : SstRelationshipPage(service, "contratos")
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "visao")] public string? ViewName { get; set; }
    [BindProperty(SupportsGet = true, Name = "negociacao")] public string? NegotiationStage { get; set; }
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int? PageSize { get; set; }
    public bool Finance => Service.Finance;
    public bool Reports => Service.Reports;
    public bool MayNegotiate => Service.MayNegotiate;
    public bool NegotiationsView => ViewName == "negociacoes";

    protected override void AddFilters(Dictionary<string, string?> filters)
    {
        filters["situacao"] = State;
        filters["visao"] = ViewName;
        filters["negociacao"] = NegotiationStage;
        filters["tamanho"] = PageSize?.ToString(CultureInfo.InvariantCulture);
    }
}
