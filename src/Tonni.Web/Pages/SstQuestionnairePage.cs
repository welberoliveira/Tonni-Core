using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstQuestionnairePageModel(SstQuestionnaires service) : RecordForm
{
    protected SstQuestionnaires Service { get; } = service;
    [BindProperty(SupportsGet = true, Name = "avaliacao")] public Guid? Assessment { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "grupo")] public Guid? Group { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public IReadOnlyList<SstQuestionnaireAssessment> Assessments { get; protected set; } = [];
    public string Root => Request.PathBase + SstQuestionnaires.Path;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 5000);

    public string Link(string suffix = "", int? page = null, string? handler = null) => QueryHelpers.AddQueryString(Root + suffix,
        new Dictionary<string, string?> { ["avaliacao"] = Assessment?.ToString("D"), ["estabelecimento"] = Site?.ToString("D"),
            ["empregador"] = Employer?.ToString("D"), ["grupo"] = Group?.ToString("D"),
            ["situacao"] = Status, ["q"] = Search, ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
            ["handler"] = handler });
}
