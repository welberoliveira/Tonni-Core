using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstWorkerTransferFormModel(SstWorkerTransfers transfers, SstStructure structure) : RecordForm
{
    public sealed class Entry
    {
        public Guid Worker { get; set; }
        public int Version { get; set; }
        public Guid Role { get; set; }
        public string? Registration { get; set; }
        public string? Employment { get; set; }
        public DateOnly? Admission { get; set; }
        public Guid? ThirdPartyId { get; set; }

        public SstTransferLine ToLine() => new(Worker, Version, Role, Registration, Employment, Admission, ThirdPartyId);
    }

    [BindProperty(SupportsGet = true, Name = "origem")] public Guid? Source { get; set; }
    [BindProperty(SupportsGet = true, Name = "destino")] public Guid? Destination { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? SingleWorker { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnTo { get; set; }
    [BindProperty] public string? Reason { get; set; }
    [BindProperty] public List<Entry> Lines { get; set; } = [];
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Roles { get; private set; } = [];
    public IReadOnlyList<SstChoice> ThirdParties { get; private set; } = [];
    public SstDirectoryPage<string, SstTransferCandidate>? Candidates { get; private set; }
    public IReadOnlyList<SstTransferCandidate> Selected { get; private set; } = [];
    public SstTransferPreview? Preview { get; private set; }
    public string Back => LocalReturn(ReturnTo, "/trabalhadores") ?? $"{Request.PathBase}/trabalhadores";
    public bool EmployerChanged { get; private set; }
    public string FilterLink(int page) => QueryHelpers.AddQueryString($"{Request.PathBase}/trabalhadores/transferir", new Dictionary<string, string?>
    {
        ["origem"] = Source?.ToString("D"), ["destino"] = Destination?.ToString("D"), ["q"] = Search,
        ["p"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture), ["voltar"] = ReturnTo
    });

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        await LoadSitesAsync(ct);
        if (!ModelState.IsValid) return FormError("Confira os filtros da transferência.");
        if (!Source.HasValue || !Destination.HasValue) return Page();
        try
        {
            if (SingleWorker is Guid worker) await LoadSelectionAsync([worker], initialize: true, ct);
            else await LoadCandidatesAsync(ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostSelecionarAsync(Guid[]? selecionados, CancellationToken ct)
    {
        await LoadSitesAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os trabalhadores selecionados.");
            await LoadSelectionAsync(selecionados, initialize: true, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error)
        {
            if (ValidPair()) await LoadCandidatesAsync(ct);
            return FormError(error.Message);
        }
    }

    public async Task<IActionResult> OnPostPreverAsync(CancellationToken ct)
    {
        await LoadSitesAsync(ct);
        try
        {
            await LoadSelectionAsync(Lines.Select(row => row.Worker).ToArray(), initialize: false, ct);
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira as matrículas, funções e datas do destino.");
            Preview = await transfers.PreviewAsync(new(Source!.Value, Destination!.Value, Reason, Lines.Select(row => row.ToLine()).ToArray()), ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostConfirmarAsync(string? previa, CancellationToken ct)
    {
        await LoadSitesAsync(ct);
        try
        {
            var receipt = await transfers.ConfirmAsync(previa, ct);
            TempData["RegistroSalvo"] = "Transferência concluída.";
            return RedirectToPage("/SstWorkerTransferHistory", new { id = receipt.Id, voltar = Back });
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadSitesAsync(CancellationToken ct)
    {
        transfers.RequireManage();
        Sites = await structure.OptionsAsync(SstStructure.Workers, ct);
    }

    private bool ValidPair() => Source.HasValue && Destination.HasValue && Source != Destination
        && Sites.Any(row => row.Id == Source) && Sites.Any(row => row.Id == Destination);

    private Guid RequirePair() => ValidPair() ? Source!.Value
        : throw new Tonni.Application.InvalidData("Selecione estabelecimentos ativos e diferentes desta filial.");

    private async Task LoadCandidatesAsync(CancellationToken ct) =>
        Candidates = await transfers.CandidatesAsync(RequirePair(), Search, PageNumber ?? 1, ct);

    private async Task LoadSelectionAsync(Guid[]? selection, bool initialize, CancellationToken ct)
    {
        var source = RequirePair();
        var sourceSite = await structure.GetAsync(SstStructure.Establishments, source, ct);
        var destinationSite = await structure.GetAsync(SstStructure.Establishments, Destination!.Value, ct);
        EmployerChanged = sourceSite.Form.Parent != destinationSite.Form.Parent;
        Roles = (await structure.RoleChoicesAsync(null, ct)).Where(row => row.Establishment == Destination).ToArray();
        ThirdParties = await structure.ThirdPartyOptionsAsync(destinationSite.Form.Parent, false, ct);
        var selected = await transfers.SelectionAsync(source, selection, ct);
        if (initialize) Lines = selected.Select(row => new Entry { Worker = row.Id, Version = row.Version, Employment = row.Employment }).ToList();
        Selected = selected;
    }
}
