using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarOpportunityFormModel(SolarSales sales, SolarMetaConnections meta) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Unit { get; set; }
        public Guid Responsible { get; set; }
        public string? Title { get; set; }
        public string? Origin { get; set; }
        public Guid? CampaignRevision { get; set; }
        public string? Contact { get; set; }
        public string? Need { get; set; }
        public DateOnly? FollowUp { get; set; }
        public string? Estimate { get; set; }
        public int Version { get; set; }
        public int MetaLeadVersion { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public Guid? Source { get; private set; }
    public Guid? CampaignSource { get; private set; }
    public SolarOpportunityView? Existing { get; private set; }
    public SolarMetaLeadDetail? MetaLead { get; private set; }
    public IReadOnlyList<SolarUnitOption> Units { get; private set; } = [];
    public IReadOnlyList<SolarResponsible> People { get; private set; } = [];
    public IReadOnlyList<SolarEngineeringOption> Campaigns { get; private set; } = [];
    public bool FixedUnit => Id.HasValue || Source.HasValue;
    public bool Finance => sales.Finance;
    public string Base => $"{Request.PathBase}/oportunidades";
    public string Back => Id.HasValue ? $"{Base}/{Id:D}" : Source.HasValue ? $"{Request.PathBase}/unidades/{Source:D}"
        : MetaLead is { } lead ? $"{Request.PathBase}{SolarMetaConnections.InboxPath}/{lead.Record.Id:D}"
        : CampaignSource.HasValue ? $"{Request.PathBase}/marketing/{CampaignSource:D}" : Base;
    public string FormAddress => Id.HasValue ? $"{Base}/{Id:D}/editar" : QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?>
        { ["unidade"] = Source?.ToString("D"), ["campanha"] = CampaignSource?.ToString("D"), ["contatoMeta"] = MetaLead?.Record.Id.ToString("D") });

    private async Task LoadAsync(Guid? id, Guid? unit, Guid? campaign, Guid? lead, CancellationToken ct)
    {
        Id = id;
        Source = id is null ? unit : null;
        CampaignSource = id is null ? campaign : null;
        if (id is null && lead is Guid capture) MetaLead = await meta.ReadLeadAsync(capture, ct);
        Units = await sales.UnitOptionsAsync(ct);
        People = await sales.PeopleAsync(ct);
        if (id is Guid key) Existing = await sales.ReadOpportunityAsync(key, ct);
        Campaigns = await sales.CampaignsAsync(Existing?.CampaignRevision, ct);
        if (Source is Guid source && !Units.Any(item => item.Id == source)) throw new MissingRecord();
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? unidade, Guid? campanha, Guid? contatoMeta, CancellationToken ct)
    {
        await LoadAsync(id, unidade, campanha, contatoMeta, ct);
        if (MetaLead?.Record.Opportunity is Guid converted)
            return LocalRedirect($"{Base}/{converted:D}");
        if (MetaLead?.Record.Archived == true) return LocalRedirect(Back);
        if (Existing is { } row)
        {
            if (row.State is SolarSales.Won or SolarSales.Lost) return LocalRedirect(Back);
            Input = new() { Unit = row.Unit, Responsible = row.Responsible, Title = row.Title, Origin = row.Origin, Contact = row.Contact,
                Need = row.Need, FollowUp = row.FollowUp, Estimate = SolarNumber.Format(row.Estimate), Version = row.Version, CampaignRevision = row.CampaignRevision };
        }
        else
        {
            if (CampaignSource is Guid campaign)
            {
                if (!Campaigns.Any(item => item.Id == campaign)) throw new MissingRecord();
                Input.CampaignRevision = campaign;
                Input.Origin = SolarEngineering.Campaign;
            }
            if (People.Count == 1) Input.Responsible = People[0].Id;
            if (Source is Guid unit)
            {
                Input.Unit = unit;
                Input.Title = (await sales.ReadUnitAsync(unit, ct)).Client;
            }
            if (MetaLead is { } lead)
            {
                Input.Title = lead.Record.Name;
                Input.Contact = lead.OpportunityContact;
                Input.Origin = SolarEngineering.Campaign;
                Input.MetaLeadVersion = lead.Version;
            }
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? unidade, Guid? campanha, Guid? contatoMeta, CancellationToken ct)
    {
        await LoadAsync(id, unidade, campanha, contatoMeta, ct);
        try
        {
            if (!ModelState.IsValid || Source.HasValue && Source.Value != Input.Unit)
                throw new InvalidData("Confira os dados da oportunidade e o vínculo de origem.");
            var input = new SolarOpportunityInput(Input.Operation, Input.Unit, Input.Title, Input.Origin, Input.Contact, Input.Need,
                Input.Responsible, Input.FollowUp, SolarNumber.Parse(Input.Estimate, "valor estimado"), Input.Version, Input.CampaignRevision);
            var key = MetaLead is { } lead
                ? await meta.ConvertLeadAsync(lead.Record.Id, Input.MetaLeadVersion, input, sales, ct)
                : await sales.SaveOpportunityAsync(id, input, ct);
            return Saved("/SolarOpportunities", key, "Oportunidade salva.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
