using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstPpeDeliveryFormModel(SstPpe service, SstStructure structure) : SstPpePage(service)
{
    [BindProperty] public SstPpeDeliveryInput Input { get; set; } = new(null, null, 1, null, null, false, null);
    [BindProperty(SupportsGet = true, Name = "trocar")] public Guid? ExchangeSource { get; set; }
    [BindProperty(SupportsGet = true, Name = "ficha")] public bool FromWorker { get; set; }
    public SstPpeDelivery? Detail { get; private set; }
    public SstPpeDelivery? Original { get; private set; }
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstChoice> Lots { get; private set; } = [];
    public IReadOnlyList<SstChoice> Projects { get; private set; } = [];
    private SstPpeTabletWorker? TabletWorker { get; set; }
    public Guid? FixedWorker => Original?.WorkerId ?? (FromWorker || Tablet ? Worker : null);
    private string WorkerPage => $"{Request.PathBase}/trabalhadores/{FixedWorker:D}";
    public string Back => Tablet ? TabletWorkerPath : Detail is { } row ? Link($"/{row.Id:D}") : Original is { } old ? Link($"/{old.Id:D}") : FixedWorker.HasValue ? WorkerPage : Link();
    public string FormAddress => QueryHelpers.AddQueryString(Detail is { } row ? Link($"/{row.Id:D}/editar") : Link("/nova"),
        new Dictionary<string, string?> { ["trocar"] = ExchangeSource?.ToString("D"), ["ficha"] = FromWorker ? "true" : null });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem da entrega.");
        await LoadAsync(id, null, false, ct);
        Input = Detail is { } row
            ? new(row.WorkerId, row.LotId, row.Quantity, row.DeliveredOn, row.ReplacementOn, Tablet, TabletWorker?.Name, row.Version, Project: row.ProjectId ?? Guid.Empty)
            : new(FixedWorker ?? Worker, null, Original?.Quantity ?? 1, SstPpe.Today, null, Original is not null || Tablet, TabletWorker?.Name,
                Operation: Guid.NewGuid(), Exchange: Original?.Id, ExchangeVersion: Original?.Version ?? 0, Project: Original?.ProjectId ?? Guid.Empty);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, Input.Lot, true, ct);
        try
        {
            if (!ModelState.IsValid || FixedWorker.HasValue && Input.Worker != FixedWorker || Input.Exchange != ExchangeSource)
                throw new Tonni.Application.InvalidData("Confira os dados da entrega e seu vínculo de origem.");
            var saved = await Ppe.SaveDeliveryAsync(id, Input, ct);
            TempData["RegistroSalvo"] = Input.Confirm ? "Recebimento registrado e estoque atualizado." : "Entrega salva. Aguardando confirmação.";
            return LocalRedirect(!Tablet && FromWorker && FixedWorker.HasValue ? WorkerPage : Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, Guid? selectedLot, bool posting, CancellationToken ct)
    {
        Ppe.Require();
        if (id is Guid record)
        {
            Detail = await Ppe.DeliveryAsync(record, ct);
            if (!Ppe.CanManage(Detail) || !posting && !Ppe.MayEdit(Detail)) throw new AccessDenied();
        }
        if (ExchangeSource is Guid source)
        {
            Ppe.RequireAdmin();
            Original = await Ppe.DeliveryAsync(source, ct);
        }
        if (Tablet)
        {
            if (Worker is not Guid worker || Detail is { } editing && editing.WorkerId != worker || Original is { } original && original.WorkerId != worker)
                throw new MissingRecord();
            var person = await Ppe.TabletWorkerAsync(worker, ct);
            if (!person.CanReceive) throw new Tonni.Application.InvalidData("O trabalhador está indisponível para novas entregas.");
            TabletWorker = person;
            Workers = [new(person.Id, person.Registration + " · " + person.Name)];
        }
        else Workers = await structure.WorkerChoicesAsync(null, ct);
        if (FixedWorker is Guid fixedWorker && !Workers.Any(row => row.Id == fixedWorker)) throw new MissingRecord();
        Lots = await Ppe.LotChoicesAsync(selectedLot ?? Detail?.LotId, ct);
        Projects = await Ppe.ProjectChoicesAsync(false, false, ct, Detail?.ProjectId ?? Original?.ProjectId);
    }
}
