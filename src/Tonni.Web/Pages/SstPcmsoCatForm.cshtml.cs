using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstPcmsoCatFormModel(SstPcmso service) : RecordForm
{
    [BindProperty] public SstPcmsoCatInput Input { get; set; } = new();
    public Guid ProgramId { get; private set; }
    public SstPcmsoDetail ProgramInfo { get; private set; } = null!;
    public SstPcmsoCatRow? Detail { get; private set; }
    public SstPcmsoCatOptions Options { get; private set; } = new([], [], [], null, null);
    public string DirectoryPath => $"{Request.PathBase}/pcmso/{ProgramId:D}/cat";
    public string FormPath => Detail is { } detail ? $"{DirectoryPath}/{detail.Record.Id:D}/editar" : DirectoryPath + "/nova";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, [FromRoute] Guid? record, CancellationToken ct)
    {
        await LoadAsync(id, record, ct);
        var row = Detail?.Record;
        if (row is { Active: false }) return LocalRedirect(DirectoryPath + "?arquivadas=true");
        Input = row is null ? new(Operation: Guid.NewGuid(), Role: Options.FixedRole, Group: Options.FixedGroup, IssuedOn: SstTrainings.Today)
            : new(row.OperationId, row.WorkerId, row.RoleId, row.GroupId, row.Receipt, row.InitialReceipt,
                row.IssuedOn, row.Communication, row.Occurrence, row.DiseaseCode, true, row.Version);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, [FromRoute] Guid? record, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do registro da CAT.");
            await service.SaveCatAsync(id, record, Input, ct);
            TempData["RegistroSalvo"] = "Registro da CAT salvo.";
            return LocalRedirect($"{Request.PathBase}/pcmso/{id:D}/cat");
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, record, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, record, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid id, Guid? record, CancellationToken ct)
    {
        ProgramId = id;
        Detail = record.HasValue ? await service.ReadCatAsync(id, record.Value, ct) : null;
        Options = await service.CatOptionsAsync(id, Search, Input.Worker, ct);
        ProgramInfo = await service.ReadAsync(id, ct);
    }
}
