using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;

namespace Tonni.Application;

internal static class SstReportPresentation
{
    public static string? NormalizeColor(string? raw, string label) => string.IsNullOrEmpty(raw) ? null
        : "#" + (ReportColor.Parse(raw) ?? throw new InvalidData($"Informe {label.ToLowerInvariant()} no formato hexadecimal.")).Hex;

    public static async Task<ReportImage?> LogoAsync(TonniDb db, Guid company, CancellationToken ct)
    {
        var logo = await db.CompanyAppearances.AsNoTracking().Where(item => item.CompanyId == company)
            .Select(item => item.Logo).SingleOrDefaultAsync(ct);
        return logo is null ? null : ReportImage.Normalize(logo, 600);
    }

    public static async Task<(string Name, ReportImage Image)> ReadCoverAsync(Upload file, FileVerification verifier, CancellationToken ct)
    {
        var name = Path.GetFileName(file.Name.Replace('\\', '/'));
        if (file.Length is <= 0 or > WorkService.StageUploadLimit) throw new InvalidData("Envie uma imagem de até 3 MB.");
        if (name.Length is 0 or > 160 || name.Any(char.IsControl)) throw new InvalidData("Confira o nome do arquivo da capa.");
        var bytes = new byte[(int)file.Length];
        try { await file.Content.ReadExactlyAsync(bytes, ct); }
        catch (EndOfStreamException) { throw new InvalidData("O arquivo da capa está incompleto."); }
        if (await file.Content.ReadAsync(new byte[1], ct) != 0 || FileVerification.MediaType(name, bytes) is not ("image/png" or "image/jpeg"))
            throw new InvalidData("Envie uma imagem PNG ou JPEG válida para a capa.");
        if (!await verifier.CleanAsync(bytes, ct)) throw new InvalidData("A imagem da capa não passou na verificação de arquivos.");
        var artwork = ReportImage.Normalize(bytes, 1600)
            ?? throw new InvalidData("A imagem da capa é inválida ou supera o limite de 16 megapixels.");
        return (name, artwork);
    }

    public static async Task<IReadOnlyList<DocumentOption>> ReportOptionsAsync(TonniDb db, Guid company, Guid? selected, CancellationToken ct) =>
        await (from revision in db.DocumentRevisions.AsNoTracking()
               join template in db.DocumentTemplates.AsNoTracking() on new { revision.CompanyId, Id = revision.TemplateId }
                   equals new { template.CompanyId, template.Id }
               where revision.CompanyId == company && template.Kind == "Relatório"
                  && (revision.Id == selected || template.Active && revision.Number == template.Published)
               orderby revision.Name, revision.Number
               select new DocumentOption(revision.Id, revision.Name, revision.Number, template.Active, template.Kind)).ToArrayAsync(ct);
}
