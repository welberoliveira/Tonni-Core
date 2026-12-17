using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class RentalSettingsModel(Access access, Product product) : PageModel
{
    public string Branch => access.Unit.Branch;
    public IReadOnlyList<NavigationGroup> Sections { get; private set; } = [];

    public void OnGet()
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        var unit = access.Unit;
        var finance = unit.Can(Permission.Finance);
        var operations = unit.Can(Permission.Operations);
        var groups = new List<NavigationGroup>
        {
            new("Perfil", [new("/conta/perfil", "Meu perfil"), new("/conta/seguranca#alterar-senha", "Alterar senha")])
        };
        if (unit.Administrator)
        {
            var company = new List<NavigationLink> { new("/administracao", "Dados da empresa"), new("/filiais", "Matriz e filiais"),
                new("/configuracao", "Parâmetros do fluxo") };
            if (operations) company.Add(new(RentalLocations.Path, RentalLocations.Title));
            if (access.CanManageCompany)
                company.AddRange([new("/configuracao/aparencia", "Aparência e logotipo"), new("/configuracao/modelos", "Modelos de documentos"),
                    new("/configuracao/etapas", "Etapas e transições"), new("/configuracao/campos", "Campos obrigatórios"),
                    new("/configuracao/aprovacoes", "Regras de aprovação"), new("/configuracao/emissao", "Documentos por etapa"),
                    new(RentalModules.Path, RentalModules.Title)]);
            if (RentalPlanPortal.CanRead(unit)) company.Add(new(RentalPlanPortal.Path, RentalPlanPortal.Title));
            if (RentalAccountClosure.MayManage(access)) company.Add(new(RentalAccountClosure.Path, RentalAccountClosure.Title));
            groups.Add(new("Organização", company));
        }
        if (operations && (finance || unit.Administrator))
        {
            var commercial = new List<NavigationLink>();
            if (unit.Administrator) commercial.Add(new(RentalAssetCategories.Path, RentalAssetCategories.Title));
            if (finance) commercial.Add(new("/tabela-precos", RentalPricing.Title));
            if (unit.Administrator && finance)
                commercial.AddRange([new(RentalPublicCatalog.Path, RentalPublicCatalog.Title), new(RentalPublicCatalog.SitePath, "Meu site")]);
            groups.Add(new("Comercial", commercial));
        }
        if (finance)
        {
            var entries = new List<NavigationLink> { new(RentalCashAccounts.Path, "Contas de caixa"), new("/contas-a-receber", "Contas a receber"),
                new("/contas-a-pagar", "Contas a pagar") };
            if (unit.Administrator) entries.AddRange([new(RentalFinancialCategories.Path, RentalFinancialCategories.Title),
                new(RentalLateCharges.Path, RentalLateCharges.Title)]);
            groups.Add(new("Financeiro", entries));
        }
        if (unit.Administrator)
        {
            groups.Add(new("Segurança", [new("/equipe", "Equipe e convites"), new("/perfis", "Perfis de acesso"),
                new("/permissoes", "Permissões"), new("/auditoria", "Auditoria")]));
            var connections = new List<NavigationLink> { new("/integracoes", "Integrações da empresa") };
            if (DirectoryCsvImports.Available(DirectoryCsvImports.Equipment, unit) || DirectoryCsvImports.Available(DirectoryCsvImports.Clients, unit)
                || DirectoryCsvImports.Available(DirectoryCsvImports.Suppliers, unit)) connections.Add(new(DirectoryCsvImports.RentalPath, DirectoryCsvImports.Title));
            if (RentalReportSchedules.MayManage(unit)) connections.Add(new(RentalReportSchedules.Path, RentalReportSchedules.Title));
            if (RentalCalendar.CanManage(unit)) connections.Add(new(RentalCalendar.Path, RentalCalendar.Title));
            groups.Add(new("Integrações", connections));
        }
        Sections = Navigation.ForRentalModules(groups, access);
    }
}
