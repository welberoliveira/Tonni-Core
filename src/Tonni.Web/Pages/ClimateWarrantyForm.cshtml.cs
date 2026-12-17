using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateWarrantyFormModel(ClimateAftercare service) : PageModel
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public int Version { get; set; }
        public string? Service { get; set; }
        public DateOnly? StartsOn { get; set; }
        public int? Days { get; set; }
        public string? Conditions { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? PageNumber { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnTo { get; set; }
    public Guid? Id { get; private set; }
    public ClimateExecution Origin { get; private set; } = null!;
    public string? Error { get; private set; }
    public string Back
    {
        get
        {
            if (Id.HasValue) return DetailLink(Id.Value);
            var visit = $"{Request.PathBase}/visitas/{Origin.OrderId:D}";
            var history = $"{Request.PathBase}/historico/{Origin.OrderId:D}";
            var path = ReturnTo?.Split('?', 2)[0];
            return ReturnTo is not null && Url.IsLocalUrl(ReturnTo) && (path == visit || path == history) ? ReturnTo : visit;
        }
    }

    private string DetailLink(Guid id) => QueryHelpers.AddQueryString($"{Request.PathBase}/garantias/{id:D}",
        new Dictionary<string, string?> { ["q"] = Search, ["situacao"] = State, ["p"] = PageNumber?.ToString(CultureInfo.InvariantCulture) });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? ordem, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        if (id.HasValue)
        {
            var row = await service.WarrantyAsync(id.Value, ct);
            if (row.Issued.HasValue || row.Archived.HasValue || row.OrderArchived) return LocalRedirect(DetailLink(row.Id));
            Origin = await service.DetailAsync(row.OrderId, ct);
            Input = new() { Version = row.Version, Service = row.Service, StartsOn = row.StartsOn,
                Days = row.EndsOn.DayNumber - row.StartsOn.DayNumber + 1, Conditions = row.Conditions };
        }
        else
        {
            if (!ordem.HasValue) return LocalRedirect($"{Request.PathBase}/visitas");
            Origin = await service.DetailAsync(ordem.Value, ct);
            if (Origin.WarrantyId.HasValue) return LocalRedirect(DetailLink(Origin.WarrantyId.Value));
            if (Origin.Archived || !Origin.Confirmed) return LocalRedirect(Back);
            Input.StartsOn = ClimateAgenda.LocalDay(Origin.Performed);
            Input.Service = Origin.Service.Length <= 150 ? Origin.Service : null;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, [FromQuery] Guid? ordem, CancellationToken ct)
    {
        service.Require(true);
        Id = id;
        var order = id.HasValue ? (await service.WarrantyAsync(id.Value, ct)).OrderId : ordem ?? throw new MissingRecord();
        Origin = await service.DetailAsync(order, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do formulário.");
            var saved = await service.SaveAsync(id, new(Input.Operation, order, Input.Service ?? "", Input.StartsOn ?? default,
                Input.Days ?? 0, Input.Conditions ?? "", Input.Version), ct);
            TempData["RegistroSalvo"] = "Garantia salva.";
            return LocalRedirect(DetailLink(saved));
        }
        catch (Tonni.Application.InvalidData error) { return Failure(error.Message, 400); }
        catch (ConcurrentEdit error) { return Failure(error.Message, 409); }
    }

    private IActionResult Failure(string message, int status)
    {
        Response.StatusCode = status;
        Error = message;
        return Page();
    }
}
