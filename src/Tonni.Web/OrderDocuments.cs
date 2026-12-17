using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web;

public sealed class OrderDocuments(WorkService work, DocumentTemplates templates, Access access, AccessService security, Product product, TonniDb db)
{
    public async Task<(byte[] Content, string Name)> CreateAsync(Guid id, CancellationToken ct)
    {
        var view = await work.GetAsync(id, true, ct);
        if (view.Order.Closed is null) throw new InvalidData("Conclua as etapas para emitir o documento final.");
        if (product.Slug == "sst" && !access.Unit.Can(Permission.Clinical)) throw new AccessDenied();
        var conclusion = Ui.Date(view.Order.Closed.Value);
        var lines = new List<string> { product.Name, view.Order.Number + " · " + view.Order.Title,
            access.Unit.Company + " · " + access.Unit.Branch, "Cliente: " + view.Client, "Conclusão: " + conclusion, "" };
        var title = view.DocumentTitle;
        if (view.DocumentRevisionId is Guid revisionId)
        {
            var revision = await templates.PublishedAsync(revisionId, ct) ?? throw new MissingRecord();
            var rendered = DocumentTemplates.Render(new(revision.Name, revision.Heading, revision.Body), new Dictionary<string, string>
            {
                ["segmento"] = product.Name, ["empresa"] = access.Unit.Company, ["filial"] = access.Unit.Branch, ["cliente"] = view.Client,
                ["ordem"] = view.Order.Title, ["protocolo"] = view.Order.Number, ["conclusao"] = conclusion,
                ["etapa"] = "Encerramento da operação",
                ["emissao"] = product.Slug == "agua-e-gas" && view.Order.WaterBrandVersion.HasValue ? conclusion : Ui.Date(DateTimeOffset.UtcNow)
            });
            title = rendered.Heading;
            lines.InsertRange(0, [revision.Name + " · Revisão " + revision.Number, "", rendered.Body, ""]);
        }
        foreach (var item in view.History)
        {
            var stage = view.StageDefinitions?.GetValueOrDefault(item.Stage);
            lines.Add((stage?.Title ?? "Etapa registrada") + " · " + Ui.Date(item.Created));
            if (item.Held) lines.Add("Registro mantido na etapa pela condição do fluxo.");
            if (item.Stage == "checklists" && view.Checklist is { } checklist) lines.Add(checklist.Name + " · revisão " + checklist.Revision);
            foreach (var pair in WorkService.DisplayValues(item.Values))
            {
                var field = stage?.Fields.FirstOrDefault(field => field.Key == pair.Key);
                lines.Add((field?.Label ?? "Informação registrada") + ": " + Ui.FieldValue(field, pair.Value));
            }
            lines.Add("");
        }
        security.Log(id, "ordem.documento_exportar");
        await db.SaveChangesAsync(ct);
        var brand = await WaterDocumentBrand.ForVersionAsync(db, view.Order.CompanyId, view.Order.WaterBrandVersion, access.Unit.Company, ct);
        return (PdfReport.Create(title, lines, brand: brand), view.Order.Number + ".pdf");
    }
}
