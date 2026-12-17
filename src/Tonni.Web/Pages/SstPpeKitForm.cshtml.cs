using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPpeKitFormModel(SstPpe service) : RecordForm
{
    public sealed class Fields
    {
        public string? Name { get; set; }
        public int Version { get; set; }
        public List<Line> Items { get; set; } = [];
    }
    public sealed class Line
    {
        public Guid? Lot { get; set; }
        public int Quantity { get; set; } = 1;
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public IReadOnlyList<SstChoice> Lots { get; private set; } = [];
    public string BasePath => $"{Request.PathBase}/epis/kits";
    public string Back => Id.HasValue ? $"{BasePath}/{Id:D}" : BasePath;
    public string FormPath => Id.HasValue ? $"{Back}/editar" : $"{Back}/novo";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        var detail = await PrepareAsync(id, ct);
        if (detail is { Record.Active: false }) return LocalRedirect(Back);
        Input = detail is null ? new() { Items = [new()] } : new()
        {
            Name = detail.Record.Name, Version = detail.Record.Version,
            Items = detail.Items.Select(row => new Line { Lot = row.Lot, Quantity = row.Quantity }).ToList()
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await PrepareAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a composição do kit.");
            var data = new SstPpeKitInput(Input.Name, Input.Items.Select(row => new SstPpeKitLine(row.Lot.GetValueOrDefault(), row.Quantity)).ToArray(), Input.Version);
            var saved = await service.SaveKitAsync(id, data, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Kit atualizado." : "Kit cadastrado.";
            return LocalRedirect($"{BasePath}/{saved:D}");
        }
        catch (Tonni.Application.InvalidData error)
        {
            if (Input.Items.Count == 0) Input.Items.Add(new());
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task<SstPpeKitDetail?> PrepareAsync(Guid? id, CancellationToken ct)
    {
        service.RequireAdmin();
        Id = id;
        var detail = id is Guid key ? await service.KitAsync(key, ct) : null;
        var choices = await service.LotChoicesAsync(null, ct);
        var visible = choices.Select(row => row.Id).ToHashSet();
        var previous = detail?.Items.Where(row => !visible.Contains(row.Lot)).Select(row => new SstChoice(row.Lot,
            $"{row.Equipment} · {SstPpe.MaterialName(row.IsPpe)} · {SstPpe.ApprovalLabel(row.Approval)} · lote {row.Batch} · indisponível")) ?? [];
        Lots = [.. choices, .. previous];
        return detail;
    }
}
