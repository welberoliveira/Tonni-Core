using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarProposalSettingsModel(SolarEngineering engineering) : RecordForm
{
    public sealed class Fields
    {
        public int ValidityDays { get; set; }
        public int LinkDays { get; set; }
        public bool MarkExpired { get; set; }
        public Guid? Template { get; set; }
        public string? CommercialNotes { get; set; }
        public string? Terms { get; set; }
        public string? Tariff { get; set; }
        public string? SunHours { get; set; }
        public string? Loss { get; set; }
        public string? ModuleWatts { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public IReadOnlyList<SolarEngineeringOption> Templates { get; private set; } = [];
    public string FormAddress => Request.PathBase + SolarEngineering.ProposalDefaultsPath;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var current = await engineering.ProposalDefaultsAsync(ct, manage: true);
        Templates = await engineering.ProposalTemplatesAsync(current.Template, ct);
        Input = new()
        {
            ValidityDays = current.ValidityDays, LinkDays = current.LinkDays ?? SolarProposalDefaults.StandardLinkDays,
            MarkExpired = current.MarkExpired, Template = current.Template,
            CommercialNotes = current.CommercialNotes, Terms = current.Terms, Version = current.Version,
            Tariff = SolarNumber.Format(current.Design?.Tariff), SunHours = SolarNumber.Format(current.Design?.SunHours),
            Loss = SolarNumber.Format(current.Design?.Loss), ModuleWatts = SolarNumber.Format(current.Design?.ModuleWatts)
        };
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var current = await engineering.ProposalDefaultsAsync(ct, manage: true);
        Templates = await engineering.ProposalTemplatesAsync(current.Template, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a validade e os dados da configuração.");
            var design = new SolarDesignDefaults(SolarNumber.Parse(Input.Tariff, "tarifa"), SolarNumber.Parse(Input.SunHours, "horas de sol"),
                SolarNumber.Parse(Input.Loss, "perdas"), SolarNumber.Parse(Input.ModuleWatts, "potência do módulo"));
            await engineering.SaveProposalDefaultsAsync(new(Input.ValidityDays, Input.MarkExpired, Input.Template,
                Input.CommercialNotes, Input.Terms, design, Input.Version, Input.LinkDays), ct);
            TempData["RegistroSalvo"] = "Padrões de propostas salvos.";
            return LocalRedirect(FormAddress);
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
