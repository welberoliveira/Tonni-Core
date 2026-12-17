using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstExamFormModel(SstExams service, SstStructure structure, SstRelationships relationships) : SstExamPageModel(service)
{
    [BindProperty] public SstExamInput Input { get; set; } = new(null, null, null, null, null, null, null);
    public SstExamDetail? Detail { get; private set; }
    public WorkView? Source { get; private set; }
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstProfessionalChoice> Professionals { get; private set; } = [];
    public Guid? FixedWorker => Detail?.Record.WorkerId ?? Source?.SstExposure?.WorkerId ?? Worker;
    public string FormAddress => Detail is { } item ? Link($"/{item.Record.Id:D}/editar") : Link("/novo");
    public string Back => Detail is { } item ? Link($"/{item.Record.Id:D}") : Order.HasValue ? $"{Request.PathBase}/operacao/exames/{Order:D}"
        : Worker.HasValue ? $"{Request.PathBase}/trabalhadores/{Worker:D}" : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a origem do exame.");
        await LoadAsync(id, ct);
        Input = Detail is { Record: var row }
            ? new(row.WorkerId, row.OrderId, row.ProfessionalId, row.Kind, row.Day, row.Origin, row.Procedure, row.Version)
            : new(FixedWorker, Source?.Order.Id, Professionals.Count == 1 ? Professionals[0].Id : null, Kind, SstTrainings.Today,
                Source is { } order ? $"Ordem {order.Order.Number}" : null, null, Operation: Guid.NewGuid());
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Input.Order != Source?.Order.Id || FixedWorker.HasValue && Input.Worker != FixedWorker)
                throw new Tonni.Application.InvalidData("Confira os dados e a origem do exame.");
            var saved = await Service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Agendamento salvo.";
            return LocalRedirect(!id.HasValue && (Order.HasValue || Worker.HasValue) ? Back : Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (id.HasValue)
        {
            Detail = await Service.ReadAsync(id.Value, ct);
            if (!SstExams.Editable(Detail.Record.Status)) throw new Tonni.Application.InvalidData("O exame encerrado está disponível para consulta.");
        }
        if ((Detail?.Record.OrderId ?? Order) is Guid order) Source = await Service.OrderAsync(order, ct);
        if (Worker.HasValue && Source?.SstExposure?.WorkerId is Guid linked && Worker != linked) throw new MissingRecord();
        Workers = await structure.WorkerChoicesAsync(null, ct);
        if (Source?.SstExposure is { } exposure) Workers = Workers.Where(worker => worker.Establishment == exposure.EstablishmentId).ToArray();
        if (FixedWorker is Guid selected && !Workers.Any(worker => worker.Id == selected))
        {
            if (Detail is not { Record: var row }) throw new MissingRecord();
            Workers = [.. Workers, new(row.WorkerId, $"{row.Registration} · {row.Worker}", row.EstablishmentId)];
        }
        Professionals = await relationships.ChoicesAsync(Source?.Order.ClientUnitId, Detail?.Record.ProfessionalId, ct);
    }
}
