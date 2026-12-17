using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstPcmsoSurveillanceFormModel(SstPcmso service) : RecordForm
{
    [BindProperty] public SstPcmsoFollowupInput Followup { get; set; } = new();
    [BindProperty] public SstPcmsoDiseaseInput Disease { get; set; } = new();
    public Guid ProgramId { get; private set; }
    public string Kind { get; private set; } = "";
    public bool Cases => Kind == "casos";
    public Guid? EditId { get; private set; }
    public SstPcmsoDetail ProgramInfo { get; private set; } = null!;
    public SstPcmsoCatOptions Options { get; private set; } = new([], [], [], null, null);
    public SstPcmsoFollowupRow? FollowupRecord { get; private set; }
    public SstPcmsoDiseaseRow? DiseaseRecord { get; private set; }
    public string DirectoryPath => $"{Request.PathBase}/pcmso/{ProgramId:D}/acompanhamento";
    public string FormPath => $"{DirectoryPath}/{Kind}/" + (EditId is Guid id ? $"{id:D}/editar" : "novo");
    public string Back => DirectoryPath + "?aba=" + Kind;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, [FromRoute] string tipo, [FromRoute] Guid? record, CancellationToken ct)
    {
        SetAddress(id, tipo, record);
        await LoadAsync(ct);
        if (DiseaseRecord?.Record.Active == false || FollowupRecord?.Record.Active == false)
            return LocalRedirect(Back + "&arquivados=true");
        if (Cases)
            Disease = DiseaseRecord is { Record: var row } ? new(row.OperationId, row.WorkerId, row.Cid, row.ConfirmedOn, row.EndedOn, true, row.Version)
                : new(Operation: Guid.NewGuid(), ConfirmedOn: SstTrainings.Today);
        else
            Followup = FollowupRecord is { Record: var entry } ? new(entry.OperationId, entry.WorkerId, entry.RoleId, entry.GroupId, entry.From, entry.Through, entry.Version)
                : new(Operation: Guid.NewGuid(), Role: Options.FixedRole, Group: Options.FixedGroup, From: SstTrainings.Today);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, [FromRoute] string tipo, [FromRoute] Guid? record, CancellationToken ct)
    {
        SetAddress(id, tipo, record);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do registro.");
            if (Cases) await service.SaveDiseaseAsync(id, record, Disease, ct);
            else await service.SaveFollowupAsync(id, record, Followup, ct);
            TempData["RegistroSalvo"] = "Registro salvo.";
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(ct); return FormError(error.Message, 409); }
    }

    private void SetAddress(Guid program, string kind, Guid? record)
    {
        if (kind is not ("casos" or "vinculos")) throw new MissingRecord();
        ProgramId = program;
        Kind = kind;
        EditId = record;
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        if (EditId.HasValue)
        {
            if (Cases) DiseaseRecord = await service.ReadDiseaseAsync(ProgramId, EditId.Value, ct);
            else FollowupRecord = await service.ReadFollowupAsync(ProgramId, EditId.Value, ct);
        }
        Options = await service.SurveillanceOptionsAsync(ProgramId, Cases, Search, Cases ? Disease.Worker : Followup.Worker, ct);
        ProgramInfo = await service.ReadAsync(ProgramId, ct);
    }
}
