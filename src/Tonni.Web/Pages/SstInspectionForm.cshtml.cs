using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstInspectionFormModel(SstInspections inspections, SstStructure structure, SstPrevention prevention,
    SstDeviationConfiguration deviations, SstRelationships relationships) : SstInspectionPage(inspections)
{
    [BindProperty] public SstInspectionInput Input { get; set; } = new();
    [BindProperty] public IFormFile? Evidence { get; set; }
    public SstInspectionView? Detail { get; private set; }
    public IReadOnlyList<SstChoice> Establishments { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public IReadOnlyList<SstChoice> People { get; private set; } = [];
    public IReadOnlyList<SstChecklist> Templates { get; private set; } = [];
    public IReadOnlyList<SstDeviationCategoryRow> DeviationCategories { get; private set; } = [];
    public IReadOnlyList<SstEmployerChoice> Contractors { get; private set; } = [];
    public string FormAddress => Detail is { } current ? Link($"/{current.Record.Id:D}/editar") : Link("/nova");
    public string Back => Detail is { } current ? Link($"/{current.Record.Id:D}") : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } detail && !Inspections.MayEdit(detail)) return LocalRedirect(Back);
        if (Parent.HasValue && Detail is null && !Establishments.Any(item => item.Id == Parent)) throw new MissingRecord();
        Input = Detail is { } view ? new() { Establishment = view.Record.EstablishmentId, Group = view.Record.GroupId, Checklist = view.Record.ChecklistId,
            Responsible = view.Record.ResponsibleId, Kind = view.Record.Kind, Location = view.Record.Location, Day = view.Record.Day, Deviation = view.Record.Deviation,
            DeviationCategory = view.Record.DeviationCategoryId, ObservedEmployment = view.Record.ObservedEmployment, ObservedContractor = view.Record.ObservedContractorId,
            Answers = view.Answers, Version = view.Record.Version, Operation = Guid.NewGuid() }
            : new() { Establishment = Parent, Kind = Kind is not null && SstInspections.Kinds.Contains(Kind) ? Kind : "Checklist",
                Responsible = People.Count == 1 ? People[0].Id : null, Operation = Guid.NewGuid() };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, bool concluir, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da inspeção.");
            if (id is null && Parent.HasValue && Input.Establishment != Parent) throw new Tonni.Application.InvalidData("O estabelecimento foi definido na origem deste cadastro.");
            await using var stream = Evidence?.OpenReadStream();
            var attached = Evidence is { } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            var record = await Inspections.SaveAsync(id, Input with { Complete = concluir }, attached, ct);
            TempData["RegistroSalvo"] = concluir ? "Inspeção concluída." : "Inspeção salva.";
            return LocalRedirect(Link($"/{record:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Inspections.Require();
        if (id is Guid record) Detail = await Inspections.ReadAsync(record, ct);
        Establishments = await structure.OptionsAsync(SstStructure.Groups, ct);
        Groups = await Inspections.GroupOptionsAsync(ct);
        People = await prevention.AssigneesAsync(ct);
        Templates = await Inspections.TemplateOptionsAsync(ct);
        DeviationCategories = await deviations.CategoryOptionsAsync(Detail?.Record.DeviationCategoryId, ct);
        Contractors = await relationships.EmployersAsync(true, ct);
        if (Detail?.Record.ObservedContractorId is Guid contractor && !Contractors.Any(row => row.Id == contractor))
            Contractors = [.. Contractors, new(contractor, Detail.Contractor ?? "Prestadora arquivada")];
    }
}
