using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopAttachmentDirectoryModel(OrderAttachments service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "origem")] public string? Origin { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    public WorkshopAttachmentPage? Listing { get; private set; }
    public WorkshopAttachmentRow? Selected { get; private set; }
    public bool IsWater => service.IsWater;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string List => Link("", Index);
    public string Create => Request.PathBase + OrderAttachments.Path + "/novo" + (Order is Guid id ? $"?ordem={id:D}" : "");
    public string Details(Guid id) => Link($"/{id:D}", Index);
    public string Edit(Guid id) => Request.PathBase + OrderAttachments.Path + $"/{id:D}/editar";
    public string PageLink(int page) => Link("", page);
    public string FileLink(Guid id, bool preview = false) => Request.PathBase + OrderAttachments.Path + $"/{id:D}?handler=Arquivo"
        + (preview ? "&miniatura=true" : "");

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros dos anexos.");
            if (id is Guid key) Selected = await service.ReadAsync(key, ct);
            else Listing = await service.BrowseAsync(Search, Origin, Order, Archived, Index, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnGetArquivoAsync(Guid id, bool miniatura, CancellationToken ct)
    {
        var file = await service.DownloadAsync(id, miniatura, ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return miniatura ? File(file.Data, file.MediaType) : File(file.Data, file.MediaType, file.FileName);
    }

    private string Link(string suffix, int page)
    {
        var query = new QueryString();
        if (Order is Guid order) query = query.Add("ordem", order.ToString("D"));
        if (!string.IsNullOrWhiteSpace(Search)) query = query.Add("q", Search);
        if (!string.IsNullOrWhiteSpace(Origin)) query = query.Add("origem", Origin);
        if (Archived) query = query.Add("arquivados", "true");
        if (page > 1) query = query.Add("p", page.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return Request.PathBase + OrderAttachments.Path + suffix + query;
    }
}
