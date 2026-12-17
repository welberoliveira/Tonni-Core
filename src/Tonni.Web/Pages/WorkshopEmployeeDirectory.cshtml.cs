using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WorkshopEmployeePageModel(WorkshopEmployees employeeService) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "cidade")] public string? City { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Situation { get; set; }
    [BindProperty(SupportsGet = true, Name = "tecnicos")] public bool Technicians { get; set; }
    [BindProperty(SupportsGet = true, Name = "vendedores")] public bool Sellers { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordenar")] public string? Sort { get; set; }
    protected WorkshopEmployees EmployeeService { get; } = employeeService;
    public bool HasWorkshopFields => EmployeeService.HasWorkshopFields;
    public bool ShowAddress => HasWorkshopFields && (Technicians || Sellers);

    protected void RequireEmployeePage()
    {
        EmployeeService.Require();
        if (!HasWorkshopFields && (Technicians || Sellers || !string.IsNullOrWhiteSpace(City) || !string.IsNullOrWhiteSpace(Sort)))
            throw new MissingRecord();
    }

    protected string StaffLink(string suffix = "", bool? technicians = null, int? page = null, bool? sellers = null)
    {
        var onlySellers = HasWorkshopFields && (sellers ?? Sellers);
        var onlyTechnicians = HasWorkshopFields && !onlySellers && (technicians ?? Technicians);
        var path = suffix.Length > 0 ? WorkshopEmployees.Path + suffix
            : onlySellers ? WorkshopEmployees.SellerPath : onlyTechnicians ? WorkshopEmployees.TechnicianPath : WorkshopEmployees.Path;
        var query = new QueryString();
        if (onlyTechnicians && suffix.Length > 0) query = query.Add("tecnicos", "true");
        if (onlySellers && suffix.Length > 0) query = query.Add("vendedores", "true");
        if (!string.IsNullOrWhiteSpace(Sort) && onlySellers) query = query.Add("ordenar", Sort);
        if (!string.IsNullOrWhiteSpace(Search)) query = query.Add("q", Search);
        if (!string.IsNullOrWhiteSpace(City)) query = query.Add("cidade", City);
        if (!string.IsNullOrWhiteSpace(Situation)) query = query.Add("situacao", Situation);
        if ((page ?? PageNumber) is > 1 and int index)
            query = query.Add("p", index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return Request.PathBase + path + query;
    }
}

public sealed class WorkshopEmployeeDirectoryModel(WorkshopEmployees service, TeamAdministration team) : WorkshopEmployeePageModel(service)
{
    public WorkshopEmployeePage? Directory { get; private set; }
    public WorkshopEmployeeRow? Selected { get; private set; }
    public bool MayReadCommission => EmployeeService.MayReadCommission;
    public Guid Branch => team.CurrentBranch;
    public string BranchName => EmployeeService.Branch;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string Browse(bool technicians, bool sellers = false) => StaffLink(technicians: technicians, page: 1, sellers: sellers);
    public string PageLink(int index) => StaffLink(page: index);
    public string Detail(Guid id) => StaffLink($"/{id:D}");
    public string Edit(Guid id) => StaffLink($"/{id:D}/editar");
    public string Create => StaffLink("/novo");
    public string Invite(Guid id) => Request.PathBase + $"/equipe/convites/novo?funcionario={id:D}";
    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        RequireEmployeePage();
        Sellers |= Request.Path.StartsWithSegments(WorkshopEmployees.SellerPath);
        Technicians = !Sellers && (Technicians || Request.Path.StartsWithSegments(WorkshopEmployees.TechnicianPath));
        if (id is Guid key)
        {
            Selected = await EmployeeService.ReadAsync(key, ct, Sellers);
            return;
        }
        Directory = await EmployeeService.BrowseAsync(Search, City, Situation, Technicians, Index, ct, Sellers, Sellers ? Sort : null);
    }
}
