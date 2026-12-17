using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstPcmsoSurveillanceModel(SstPcmso service) : RecordForm
{
    public sealed record Row(Guid Id, string Code, string Worker, string Context, DateOnly From, DateOnly? Through, int Version);

    [BindProperty(SupportsGet = true, Name = "aba")]
    public string? Tab { get; set; }
    public bool Cases => Tab == "casos";
    public string Kind => Cases ? "casos" : "vinculos";
    public Guid ProgramId { get; private set; }
    public SstPcmsoDetail ProgramInfo { get; private set; } = null!;
    public IReadOnlyList<Row> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string ProgramPath => $"{Request.PathBase}/pcmso/{ProgramId:D}";
    public string DirectoryPath => ProgramPath + "/acompanhamento";
    public string PageLink(int page, bool? archived = null) => $"{DirectoryPath}?aba={Kind}&p={page}&arquivados={(archived ?? Archived ? "true" : "false")}";

    public Task OnGetAsync([FromRoute] Guid id, CancellationToken ct) => LoadAsync(id, ct);

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, Guid record, SstPcmsoActivation input, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do registro.");
            if (Cases) await service.SetDiseaseActiveAsync(id, record, input, ct);
            else await service.SetFollowupActiveAsync(id, record, input, ct);
            ProgramId = id;
            TempData["RegistroSalvo"] = input.Active ? "Registro restaurado." : "Registro arquivado.";
            return LocalRedirect(PageLink(1, input.Active));
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        ProgramId = id;
        if (Cases)
        {
            var list = await service.DiseaseListAsync(id, Archived, Index, ct);
            Rows = list.Rows.Select(row => new Row(row.Record.Id, RecordCode.Format(row.Record.Number, SstPcmso.DiseasePrefix),
                row.Worker + " · " + row.Registration, row.Record.Cid, row.Record.ConfirmedOn, row.Record.EndedOn, row.Record.Version)).ToArray();
            HasNext = list.HasNext;
        }
        else
        {
            var list = await service.FollowupListAsync(id, Archived, Index, ct);
            Rows = list.Rows.Select(row => new Row(row.Record.Id, RecordCode.Format(row.Record.Number, SstPcmso.FollowupPrefix),
                row.Worker + " · " + row.Registration, row.Role, row.Record.From, row.Record.Through, row.Record.Version)).ToArray();
            HasNext = list.HasNext;
        }
        ProgramInfo = await service.ReadAsync(id, ct);
    }
}
