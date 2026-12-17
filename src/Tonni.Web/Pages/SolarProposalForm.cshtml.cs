using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarProposalFormModel(SolarEngineering service) : RecordForm
{
    public sealed class LineFields
    {
        public Guid? Item { get; set; }
        public string? Quantity { get; set; }
        public string? Cost { get; set; }
    }

    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Order { get; set; }
        public string? Title { get; set; }
        public string? Margin { get; set; }
        public DateOnly? ValidUntil { get; set; }
        public string? Payment { get; set; }
        public string? CommercialNotes { get; set; }
        public string? Terms { get; set; }
        public Guid? Template { get; set; }
        public Guid? Seller { get; set; }
        public int Version { get; set; }
        public List<LineFields> Items { get; set; } = [];
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public Guid? Order { get; private set; }
    public Guid? BasedOn { get; private set; }
    public SolarProposalView? Existing { get; private set; }
    public SolarProposalBasis? Basis { get; private set; }
    private SolarProposalDefaults Defaults { get; set; } = new();
    public SolarProposalSnapshot? Preview { get; private set; }
    public IReadOnlyList<SolarEngineeringOption> Orders { get; private set; } = [];
    public IReadOnlyList<SolarEngineeringOption> Templates { get; private set; } = [];
    public IReadOnlyList<SolarCatalogView> Catalog { get; private set; } = [];
    public SolarProposalSellerOptions Sellers { get; private set; } = new(null, []);
    public string Base => $"{Request.PathBase}/propostas";
    private string Ordered(string path, bool includeRevision = false) => QueryHelpers.AddQueryString(path, new Dictionary<string, string?>
        { ["ordem"] = Order?.ToString("D"), ["revisao"] = includeRevision ? BasedOn?.ToString("D") : null });
    public string Back => Id.HasValue || BasedOn.HasValue ? $"{Base}/{(Id ?? BasedOn):D}" : Ordered(Base);
    public string FormAddress => Id.HasValue ? $"{Back}/editar" : Ordered($"{Base}/novo", includeRevision: true);
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    private async Task LoadAsync(Guid? id, Guid? order, Guid? based, CancellationToken ct)
    {
        Id = id;
        BasedOn = id is null ? based : null;
        var source = id ?? BasedOn;
        if (source.HasValue) Existing = await service.ReadProposalAsync(source.Value, ct);
        if (order.HasValue && Existing is not null && Existing.Order != order) throw new MissingRecord();
        Order = Existing?.Order ?? order;
        if (!Order.HasValue) { Orders = await service.ProposalOrdersAsync(ct); return; }
        Basis = await service.ProposalBasisAsync(Order.Value, ct);
        Defaults = await service.ProposalDefaultsAsync(ct);
        Templates = await service.ProposalTemplatesAsync(Existing?.Snapshot.Template?.Id ?? Defaults.Template ?? Basis.DefaultTemplate, ct);
        Catalog = await service.ProposalItemsAsync(Basis, ct);
        Sellers = await service.ProposalSellerOptionsAsync(Order.Value, ct);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? ordem, Guid? revisao, CancellationToken ct)
    {
        try { await LoadAsync(id, ordem, revisao, ct); }
        catch (InvalidData error) { return FormError(error.Message); }
        if (Basis is not { } basis) return Page();
        if (Existing is { } revision)
        {
            if (!revision.Active || (id.HasValue ? revision.Published.HasValue : revision.Published is null || !revision.Current))
                return LocalRedirect(Back);
            Input = new()
            {
                Operation = id.HasValue ? revision.Id : Guid.NewGuid(), Order = revision.Order, Title = revision.Title, Payment = revision.Snapshot.Payment,
                Template = revision.Snapshot.Template?.Id ?? Guid.Empty, ValidUntil = NextValidity(revision.ValidUntil), Margin = SolarNumber.Format(revision.Snapshot.Margin),
                CommercialNotes = revision.Snapshot.CommercialNotes, Terms = revision.Snapshot.Terms,
                Seller = revision.Snapshot.Seller?.Id ?? Guid.Empty,
                Version = id.HasValue ? revision.Version : 0, Items = revision.Snapshot.Items.Select(line => new LineFields
                { Item = line.Item, Quantity = SolarNumber.Format(line.Quantity), Cost = SolarNumber.Format(line.UnitCost) }).ToList()
            };
        }
        else
        {
            Input.Order = basis.Order;
            Input.Title = basis.OrderTitle;
            Input.ValidUntil = NextValidity(null);
            Input.Template = Defaults.Template ?? basis.DefaultTemplate;
            Input.Seller = Sellers.Suggested ?? Guid.Empty;
            Input.CommercialNotes = Defaults.CommercialNotes;
            Input.Terms = Defaults.Terms;
            Input.Items = [new() { Item = basis.Module, Quantity = SolarNumber.Format(basis.Layout.Modules) },
                new() { Item = basis.Inverter, Quantity = SolarNumber.Format(basis.Layout.InverterCount) }];
        }
        if (Input.Items.Count == 2) Input.Items.Add(new());
        return Page();
    }

    private DateOnly NextValidity(DateOnly? prior)
    {
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).Date);
        return prior.HasValue && prior.Value >= today ? prior.Value : Defaults.SuggestedValidity();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? ordem, Guid? revisao, CancellationToken ct) => SubmitAsync(id, ordem, revisao, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? ordem, Guid? revisao, CancellationToken ct) => SubmitAsync(id, ordem, revisao, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? ordem, Guid? revisao, bool preview, CancellationToken ct)
    {
        try
        {
            await LoadAsync(id, ordem, revisao, ct);
            if (!ModelState.IsValid || Basis is null || Input.Order != Order || Input.Items.Count > SolarEngineering.ProposalItemsLimit)
                throw new InvalidData("Confira os dados da proposta e a operação de origem.");
            if (Input.Items.Any(row => !row.Item.HasValue && (!string.IsNullOrWhiteSpace(row.Quantity) || !string.IsNullOrWhiteSpace(row.Cost))))
                throw new InvalidData("Escolha o item do catálogo para cada quantidade ou custo informado.");
            var data = new SolarProposalInput(Input.Operation, Input.Order, BasedOn, Input.Title, SolarNumber.Parse(Input.Margin, "margem") ?? 0,
                Input.ValidUntil, Input.Payment, Input.Template, Input.Items.Where(row => row.Item.HasValue)
                    .Select(row => new SolarProposalItemInput(row.Item!.Value, SolarNumber.Parse(row.Quantity, "quantidade") ?? 0,
                        SolarNumber.Parse(row.Cost, "custo unitário"))).ToArray(), Input.Version, Input.CommercialNotes ?? "", Input.Terms ?? "", Input.Seller);
            if (preview)
            {
                Preview = await service.PreviewProposalAsync(id, data, ct);
                return Page();
            }
            return Saved("/SolarProposals", await service.SaveProposalAsync(id, data, ct), "Rascunho da proposta salvo.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
