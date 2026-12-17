using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed record SstPeopleNavigation(string? Current, Guid? Establishment = null, Guid? Employer = null)
{
    public const string Workers = "trabalhadores";
    public const string Supervisors = "encarregados";
    public const string Instructors = SstRelationships.InstructorsView;
    public const string Health = SstRelationships.HealthView;
    public const string Candidates = "candidaturas";

    public string Address(string? root, string category) => category switch
    {
        Workers or Supervisors => QueryHelpers.AddQueryString($"{root}/trabalhadores", new Dictionary<string, string?>
        {
            ["pai"] = Establishment?.ToString("D"),
            ["encarregados"] = category == Supervisors ? "true" : null
        }),
        Instructors or Health => QueryHelpers.AddQueryString($"{root}/profissionais", new Dictionary<string, string?>
        {
            ["visao"] = category,
            ["empregador"] = Employer?.ToString("D")
        }),
        _ => QueryHelpers.AddQueryString($"{root}/cipa/candidaturas", new Dictionary<string, string?>
        {
            ["estabelecimento"] = Establishment?.ToString("D"),
            ["empregador"] = Employer?.ToString("D")
        })
    };
}
