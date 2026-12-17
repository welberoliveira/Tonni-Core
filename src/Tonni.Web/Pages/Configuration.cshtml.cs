using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;
public sealed class ConfigurationModel(WorkService work, Access access, Product product, DocumentTemplates documents) : PageModel
{
    public Product Product => product;
    public WorkflowSettings? Settings { get; private set; }
    public IReadOnlyList<WorkflowSettings> Versions { get; private set; } = [];
    public int CurrentVersion => Versions.FirstOrDefault()?.Version ?? 1;
    public int SelectedVersion { get; private set; }
    public Dictionary<string, FlowRule> Rules { get; private set; } = [];
    public IReadOnlyList<DocumentOption> DocumentOptions { get; private set; } = [];
    public bool MayEdit => access.CanManageSettings(product.Slug);
    public bool MayReadCompany => access.CanReadSettings(product.Slug, companyOnly: true);
    public bool MayChooseDocument => access.CanManageSettings(product.Slug, companyOnly: true);
    public async Task OnGetAsync(int? versao, CancellationToken ct)
    {
        Versions = await work.WorkflowVersionsAsync(ct);
        SelectedVersion = versao ?? CurrentVersion;
        if (SelectedVersion != 1) Settings = Versions.FirstOrDefault(item => item.Version == SelectedVersion) ?? throw new MissingRecord();
        Rules = WorkService.ReadRules(Settings);
        DocumentOptions = await documents.OptionsAsync(Settings?.DocumentRevisionId, ct);
    }
    public async Task<IActionResult> OnPostAsync(string title, int version, CancellationToken ct)
    {
        access.RequireSettings(product.Slug, manage: true);
        var form = await Request.ReadFormAsync(ct);
        var current = await work.CurrentSettingsAsync(ct);
        var previousRules = WorkService.ReadRules(current);
        var rules = new Dictionary<string, FlowRule>(previousRules);
        foreach (var stage in product.Stages)
        {
            var prior = rules.GetValueOrDefault(stage.Key) ?? new FlowRule(null, [], false);
            rules[stage.Key] = prior with { Title = form["titulo_" + stage.Key].ToString(),
                Required = form["obrigatorio_" + stage.Key].OfType<string>().ToArray(), Approval = form.ContainsKey("aprovacao_" + stage.Key) };
        }
        var selected = current?.DocumentRevisionId;
        if (form.ContainsKey("modelo"))
        {
            var value = form["modelo"].ToString();
            if (value == "") selected = null;
            else if (Guid.TryParse(value, out var revision)) selected = revision;
            else throw new Tonni.Application.InvalidData("Selecione uma revisão publicada para o documento final.");
        }
        await work.ConfigureAsync(new ConfigInput(rules, title, selected), ct, version);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRestaurarAsync(int selection, int version, CancellationToken ct)
    {
        await work.RestoreSettingsAsync(selection, version, ct);
        return RedirectToPage();
    }
}
