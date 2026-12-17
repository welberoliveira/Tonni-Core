using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPcmsoFormModel(SstPcmso service, SstAgenda agenda, SstStructure structure, SstInspections inspections,
    SstRelationships relationships) : SstPcmsoPageModel(service)
{
    [BindProperty] public SstPcmsoInput Input { get; set; } = new(null, null, null, null, null, null, null, null, null, null, null, false, []);
    [BindProperty] public IFormFile? Cover { get; set; }
    [BindProperty] public Dictionary<int, string?> Faixas { get; set; } = [];
    public SstPcmsoDetail? Detail { get; private set; }
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public IReadOnlyList<SstChoice> Roles { get; private set; } = [];
    public IReadOnlyList<SstProfessionalChoice> Doctors { get; private set; } = [];
    public string FormAddress => Link(Detail is null ? "/novo" : $"/{Detail.Id:D}/editar");
    public string Back => Link(Detail is null ? "" : $"/{Detail.Id:D}");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o contexto do formulário de PCMSO.");
        await LoadAsync(id, ct);
        Input = Detail?.Draft is { } row ? new(row.EstablishmentId, row.GroupId, row.RoleId, row.DoctorId, row.Title, row.StartsOn, row.EndsOn,
            row.LegalRepresentative, row.RevisionNote, row.Remarks, row.Model, row.ShowWorkerCount, SstPcmso.Protocols(row.Protocols).ToArray(), row.Version,
            Presentation: new() { GroupColor = row.GroupColor ?? SstPcmso.DefaultGroupColor, ExamColor = row.ExamColor ?? SstPcmso.DefaultExamColor })
            : new(Site, null, null, Doctors.Count == 1 ? Doctors[0].Id : null, null, SstTrainings.Today, null,
                null, null, null, SstPcmso.Models[0], false, [], Operation: Guid.NewGuid(),
                Presentation: new() { GroupColor = SstPcmso.DefaultGroupColor, ExamColor = SstPcmso.DefaultExamColor });
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira as datas e os protocolos do PCMSO.");
            await using var stream = Cover?.OpenReadStream();
            var protocols = Input.Protocols?.Select((rule, index) => rule with { AgeBands = ParseBands(index) }).ToArray();
            var stored = await Service.SaveAsync(id, Input with { Protocols = protocols },
                Cover is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null, ct);
            TempData["RegistroSalvo"] = "Rascunho do PCMSO salvo.";
            return LocalRedirect(Link($"/{stored:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    public string? BandsAt(int index, SstPcmsoProtocol? protocol) => Faixas.TryGetValue(index, out var posted) ? posted
        : protocol?.AgeBands is { Length: > 0 } bands ? string.Join(", ", bands.Select(band => $"{band.MinimumAge}-{band.MaximumAge}:{band.Months}")) : null;

    private SstPcmsoAgeBand[]? ParseBands(int index)
    {
        if (Faixas.GetValueOrDefault(index) is not { } value || string.IsNullOrWhiteSpace(value)) return null;
        var bands = value.Split(',', StringSplitOptions.TrimEntries);
        if (bands.Length > SstPcmso.AgeBandLimit) throw new Tonni.Application.InvalidData($"Confira as faixas do protocolo {index + 1}.");
        return bands.Select(band =>
        {
            var pieces = band.Split(['-', ':'], StringSplitOptions.TrimEntries);
            if (pieces.Length != 3 || !int.TryParse(pieces[0], out var minimum) ||
                !int.TryParse(pieces[1], out var maximum) || !int.TryParse(pieces[2], out var months))
                throw new Tonni.Application.InvalidData($"Confira a faixa do protocolo {index + 1}. Use o formato 18-39:24.");
            return new SstPcmsoAgeBand(minimum, maximum, months);
        }).ToArray();
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Service.RequireManage();
        if (id.HasValue)
        {
            Detail = await Service.ReadAsync(id.Value, ct);
            if (!Detail.Active) throw new Tonni.Application.InvalidData("Restaure o programa antes de editar.");
        }
        Sites = await agenda.SitesAsync(true, ct);
        Groups = await inspections.GroupOptionsAsync(ct);
        Roles = await structure.RoleChoicesAsync(null, ct);
        Doctors = (await relationships.ChoicesAsync(null, Detail?.Draft?.DoctorId, ct)).Where(row => row.Category == Tonni.Modules.SstClinicalGrant.ClinicalCategory
            && row.Credential.Length > 0).ToArray();
    }
}
