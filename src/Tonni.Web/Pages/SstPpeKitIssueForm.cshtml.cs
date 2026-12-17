using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPpeKitIssueFormModel(SstPpe service, SstStructure structure) : RecordForm
{
    [BindProperty] public SstPpeKitIssueInput Input { get; set; } = new(Guid.NewGuid(), 0, Guid.Empty, SstPpe.Today, null);
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    public SstPpeTabletWorker? TabletWorker { get; private set; }
    public SstPpeKitDetail Kit { get; private set; } = null!;
    public IReadOnlyList<SstChoice> Workers { get; private set; } = [];
    public IReadOnlyList<SstChoice> Projects { get; private set; } = [];
    public bool CanIssue => TabletWorker?.CanReceive != false && Kit.Record.Active && Kit.Items.Count > 0 && Kit.Items.All(row => row.Available);
    public string BasePath => $"{Request.PathBase}/epis/kits";
    public string Back => Address("");
    public string Action => Address("/entregar");
    private string Address(string suffix) => QueryHelpers.AddQueryString($"{BasePath}/{Kit.Record.Id:D}{suffix}",
        new Dictionary<string, string?> { ["trabalhador"] = Worker?.ToString("D") });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o trabalhador selecionado.");
        await PrepareAsync(id, ct);
        Input = Input with { Version = Kit.Record.Version };
        if (TabletWorker is { } person) Input = Input with { Worker = person.Id, Receiver = person.Name };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || Worker.HasValue && Input.Worker != Worker) throw new Tonni.Application.InvalidData("Confira os dados da entrega do kit.");
            if (Worker is Guid worker && !(await service.TabletWorkerAsync(worker, ct)).CanReceive)
                throw new Tonni.Application.InvalidData("O trabalhador está indisponível para novas entregas.");
            var issued = await service.IssueKitAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Recebimento do kit registrado. O estoque de todos os lotes foi atualizado.";
            var confirmation = $"{BasePath}/entregas/{issued:D}";
            return LocalRedirect(Worker is Guid selected ? QueryHelpers.AddQueryString(confirmation, "trabalhador", selected.ToString("D")) : confirmation);
        }
        catch (Tonni.Application.InvalidData error) { await PrepareAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error)
        {
            await PrepareAsync(id, ct);
            Input = Input with { Operation = Guid.NewGuid(), Version = Kit.Record.Version };
            ModelState.Remove("Input.Operation");
            ModelState.Remove("Input.Version");
            return FormError(error.Message, 409);
        }
    }

    private async Task PrepareAsync(Guid id, CancellationToken ct)
    {
        Kit = await service.KitAsync(id, ct);
        Projects = await service.ProjectChoicesAsync(false, false, ct);
        if (Worker is Guid worker)
        {
            TabletWorker = await service.TabletWorkerAsync(worker, ct);
            Workers = [new(TabletWorker.Id, TabletWorker.Registration + " · " + TabletWorker.Name)];
        }
        else Workers = await structure.WorkerChoicesAsync(null, ct);
    }
}
