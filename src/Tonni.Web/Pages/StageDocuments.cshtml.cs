using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class StageDocumentsModel(StageDocuments documents, Product product, ClimatePortal portal, Access access) : PageModel
{
    public StageDocumentOverview Overview { get; private set; } = null!;
    public Guid Order { get; private set; }
    public string? Stage { get; private set; }
    public string? Error { get; private set; }
    public bool IsPest => product.Slug == "dedetizacao";
    public bool HasSecurityReportDelivery => product.Slug == "seguranca";
    public bool CanShareWorkshop => product.Slug == "extintores" && WorkshopCertificateLinks.CanManage(access.Unit);
    public HashSet<Guid> Shareable { get; private set; } = [];
    public string Title => Stage is not null && Overview.Options.Count > 0 ? Overview.Options[0].Definition.Title : "Documentos da operação";

    public async Task OnGetAsync([FromRoute] Guid id, [FromRoute] string? etapa, CancellationToken ct)
    {
        Order = id;
        Stage = etapa;
        Overview = await documents.ReadAsync(id, etapa, ct);
        if (product.Slug == "climatizacao" && Overview.Issued.Count > 0 && ClimatePortal.CanManage(access.Unit))
            Shareable = await portal.EligibleOrderDocumentsAsync(id, ct);
    }

    public async Task<IActionResult> OnGetPreviaAsync([FromRoute] Guid id, [FromRoute] string? etapa, string kind, Guid source, CancellationToken ct)
    {
        RequireRoute(etapa, kind);
        Response.Headers.ContentDisposition = "inline";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(await documents.PreviewAsync(id, new(kind, source), ct), "application/pdf");
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, [FromRoute] string? etapa, string kind, Guid source, CancellationToken ct)
    {
        RequireRoute(etapa, kind);
        try
        {
            var result = await documents.IssueAsync(id, new(kind, source), ct);
            TempData["RegistroSalvo"] = result.Repeated ? "A emissão desta etapa já estava registrada." : "Documento emitido e registrado no histórico.";
            return LocalRedirect(Request.PathBase.Add(Request.Path).ToUriComponent());
        }
        catch (Tonni.Application.InvalidData error) { return await ReopenAsync(id, etapa, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ReopenAsync(id, etapa, error.Message, 409, ct); }
    }

    private void RequireRoute(string? stage, string kind)
    {
        if (stage is not null && !StageDocumentCatalog.For(product).Any(document => document.Key == kind && document.Stage == stage))
            throw new MissingRecord();
    }

    private async Task<IActionResult> ReopenAsync(Guid order, string? stage, string message, int code, CancellationToken ct)
    {
        await OnGetAsync(order, stage, ct);
        Error = message;
        Response.StatusCode = code;
        return Page();
    }
}
