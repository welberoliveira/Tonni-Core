using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class NfeInvalidationDirectoryModel(NfeInvalidations service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ano")] public int? Year { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public NfeInvalidationPage? Results { get; private set; }
    public NfeInvalidationRow? Detail { get; private set; }
    public bool Configured => service.Configured;
    public string Root => Request.PathBase + NfeInvalidations.Path;

    public string Link(Guid? id = null, int? page = null, string? handler = null) =>
        QueryHelpers.AddQueryString(Root + (id is Guid key ? $"/{key:D}" : ""), new Dictionary<string, string?>
        {
            ["ano"] = Year?.ToString(CultureInfo.InvariantCulture), ["situacao"] = Status,
            ["p"] = (page ?? PageNumber)?.ToString(CultureInfo.InvariantCulture), ["handler"] = handler
        });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da inutilização.");
        if (id is Guid key) Detail = await service.GetAsync(key, ct);
        else Results = await service.ListAsync(Year, Status, PageNumber ?? 1, ct);
    }

    public async Task<IActionResult> OnPostReenviarAsync([FromRoute] Guid id, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a versão do pedido.");
            await service.RetryAsync(id, version, ct);
            TempData["RegistroSalvo"] = "Pedido recolocado na fila.";
            return LocalRedirect(Link(id));
        }
        catch (Tonni.Application.InvalidData error)
        {
            Detail = await service.GetAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Detail = await service.GetAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }

    public async Task<IActionResult> OnGetXmlAsync([FromRoute] Guid id, string arquivo, CancellationToken ct)
    {
        if (arquivo is not ("pedido" or "retorno")) throw new MissingRecord();
        var file = await service.XmlAsync(id, arquivo == "retorno", ct);
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Content, "application/xml", file.Name);
    }
}
