using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed record SstEmployerScopeFields(string? EmployerGroup, Guid? Employer, Guid? Establishment, IReadOnlyList<SstEmployerSiteOption> Sites);
