using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPcmsoPlannerModel(SstPcmso service) : SstPcmsoPageModel(service)
{
    [BindProperty(SupportsGet = true)] public ushort Protocolo { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public Guid Revisao { get; set; }
    [BindProperty] public DateOnly? Dia { get; set; }
    [BindProperty] public bool Convocar { get; set; }
    [BindProperty] public bool SemConvocacao { get; set; }
    [BindProperty] public int? VersaoAutomatica { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador-foco")] public Guid? FocusWorker { get; set; }
    [BindProperty] public TimeOnly? Horario { get; set; }
    [BindProperty] public string? Local { get; set; }
    public SstPcmsoDetail Detail { get; private set; } = null!;
    public SstPcmsoPlan? Preview { get; private set; }
    public SstPcmsoPlanResult? Created { get; private set; }
    public string FormAddress => FocusWorker is Guid worker ? QueryHelpers.AddQueryString(Link($"/{Detail.Id:D}/agendar"), "trabalhador-foco", worker.ToString("D"))
        : Link($"/{Detail.Id:D}/agendar");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a revisão do protocolo.");
        var publication = Detail.Published!;
        if (Revisao != Guid.Empty && Revisao != publication.Id) throw new ConcurrentEdit("A revisão publicada mudou. Reabra o planejamento.");
        Revisao = publication.Id;
        Dia = publication.StartsOn > SstTrainings.Today ? publication.StartsOn : SstTrainings.Today;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, string? acao, Guid? trabalhador, Guid[]? trabalhadores, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o protocolo e a data do agendamento.");
            if (FocusWorker is Guid focus && (trabalhador.HasValue && trabalhador != focus || trabalhadores?.Any(item => item != focus) == true))
                throw new Tonni.Application.InvalidData("O trabalhador deve corresponder ao selecionado na conferência.");
            var selected = trabalhador ?? FocusWorker;
            var input = new SstPcmsoPlanInput(Revisao, Protocolo, Dia, selected, selected.HasValue ? null : trabalhadores,
                Convocar ? new(Horario, Local) : null, SemConvocacao, VersaoAutomatica);
            if (acao == "previa" && !trabalhador.HasValue) Preview = await Service.PlanAsync(id, input, ct);
            else if (acao == "agendar" || trabalhador.HasValue)
            {
                Created = await Service.ScheduleAsync(id, input, ct);
                Preview = await Service.PlanAsync(id, input with { Worker = FocusWorker, Workers = null }, ct);
            }
            else throw new Tonni.Application.InvalidData("Escolha prévia ou agendamento.");
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Service.RequireManage();
        Detail = await Service.ReadAsync(id, ct);
        if (Detail.Published is null || !Detail.Active) throw new Tonni.Application.InvalidData("Selecione um programa ativo com revisão publicada.");
    }
}
