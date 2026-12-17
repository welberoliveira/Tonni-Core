using System.Buffers.Binary;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record AppearanceInput(string? DisplayName, string? FieldName, string? Color, string? Description, int Version = 0);
public sealed record AppearanceView(string DisplayName, string FieldName, string Color, string Description, int Version, string? LogoPath)
{
    public string Ink => AppearanceService.ContrastColor(Color);
    public string Logo(Product product) => LogoPath ?? $"{product.Prefix}/brand/{product.Slug}/simbolo.png";
}

public sealed class AppearanceService(TonniDb db, Access access, AccessService audit, Product product, FileVerification verifier)
{
    public const int LogoLimit = 256 * 1024;
    public const string DefaultFieldName = "Modo de campo";
    private (Guid Company, AppearanceView View)? cached;
    public static AppearanceView Default(Product product) => new(product.Name, DefaultFieldName, product.Color, "", 0, null);
    public bool MayEdit => access.CanManageSettings(product.Slug, companyOnly: true);

    public void RequireViewer() => access.RequireSettings(product.Slug, companyOnly: true);

    public void RequireEditor()
    {
        if (!MayEdit) throw new AccessDenied();
    }

    public async Task<AppearanceView> ReadAsync(CancellationToken ct)
    {
        var company = access.CompanyId;
        if (cached is { } known && known.Company == company) return known.View;
        var item = await db.CompanyAppearances.AsNoTracking().Where(row => row.CompanyId == company)
            .Select(row => new { row.DisplayName, row.FieldName, row.Color, row.Description, row.Version, HasLogo = row.Logo != null })
            .SingleOrDefaultAsync(ct);
        var view = item is null ? Default(product) : new(item.DisplayName, item.FieldName, item.Color, item.Description, item.Version,
            item.HasLogo ? $"{product.Prefix}/api/v1/aparencia/logotipo/{company:D}/{item.Version}" : null);
        cached = (company, view);
        return view;
    }

    public async Task<byte[]> LogoAsync(Guid company, int version, CancellationToken ct)
    {
        if (company != access.CompanyId) throw new MissingRecord();
        return await db.CompanyAppearances.AsNoTracking().Where(row => row.CompanyId == company && row.Version == version)
            .Select(row => row.Logo).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
    }

    public async Task SaveAsync(AppearanceInput input, Upload? logo, bool removeLogo, CancellationToken ct)
    {
        await using var own = db.ProductSlug == "climatizacao" && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct) : null;
        await SaveCoreAsync(input, logo, removeLogo, climateUpload: false, ct);
        if (own is not null) await own.CommitAsync(ct);
    }

    internal async Task SaveClimateBrandAsync(string? name, string? color, int version, Upload? logo, bool removeLogo, CancellationToken ct)
    {
        RequireEditor();
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        var current = await ReadAsync(ct);
        await SaveCoreAsync(new(name, current.FieldName, color, current.Description, version), logo, removeLogo, climateUpload: true, ct);
    }

    private async Task SaveCoreAsync(AppearanceInput input, Upload? logo, bool removeLogo, bool climateUpload, CancellationToken ct)
    {
        RequireEditor();
        if (logo is not null && removeLogo) throw new InvalidData("Envie um novo logotipo ou remova o atual.");
        var displayName = SingleLine(input.DisplayName, "Nome em exibição", 80, required: true);
        var fieldName = SingleLine(input.FieldName, "Nome da operação de campo", 60, required: false);
        var color = CompanyService.Text(input.Color, "Cor do segmento", 7, required: false);
        if (color != "" && (color.Length != 7 || color[0] != '#' || !color[1..].All(Uri.IsHexDigit)))
            throw new InvalidData("Informe uma cor no formato #RRGGBB.");
        var description = CompanyService.Text(input.Description, "Descrição para a equipe", 800, required: false);
        var company = access.CompanyId;
        if (db.ProductSlug == "climatizacao" && !await DbScope.LockCompanyAsync(db, company, ct)) throw new AccessDenied();
        var row = await db.CompanyAppearances.SingleOrDefaultAsync(item => item.CompanyId == company, ct);
        if (input.Version != (row?.Version ?? 0)) throw new ConcurrentEdit();
        var image = logo is null ? null : await ReadLogoAsync(logo, climateUpload, ct);
        if (row is null)
        {
            row = new CompanyAppearance { CompanyId = company };
            db.CompanyAppearances.Add(row);
        }
        else row.Version++;
        row.DisplayName = displayName;
        row.FieldName = fieldName == "" ? DefaultFieldName : fieldName;
        row.Color = color == "" ? product.Color : color.ToUpperInvariant();
        row.Description = description;
        if (image is not null || removeLogo) row.Logo = image;
        audit.Log(company, "aparencia.salvar");
        await db.SaveChangesAsync(ct);
        cached = null;
    }

    private async Task<byte[]> ReadLogoAsync(Upload logo, bool climateUpload, CancellationToken ct)
    {
        var limit = climateUpload ? ClimateCompanyIdentity.LogoLimit : LogoLimit;
        if (logo.Length < 45 || logo.Length > limit)
            throw new InvalidData(climateUpload ? "Envie um logotipo PNG ou JPG de até 2 MB." : "Envie um logotipo PNG de até 256 KB.");
        var bytes = new byte[(int)logo.Length];
        try { await logo.Content.ReadExactlyAsync(bytes, ct); }
        catch (EndOfStreamException) { throw new InvalidData("O arquivo de logotipo está incompleto."); }
        if (climateUpload)
        {
            if (FileVerification.MediaType(logo.Name, bytes) is not ("image/png" or "image/jpeg"))
                throw new InvalidData("Use um arquivo PNG ou JPG válido.");
            if (!await verifier.CleanAsync(bytes, ct)) throw new InvalidData("A verificação do logotipo impediu o envio.");
            var normalized = ReportImage.NormalizeLogo(bytes, 1024);
            if (normalized is null || normalized.Length > limit)
                throw new InvalidData("Use um logotipo válido ou reduza as dimensões para concluir o envio.");
            return normalized;
        }
        if (FileVerification.MediaType(logo.Name, bytes) != "image/png" || !bytes.AsSpan(8, 8).SequenceEqual("\0\0\0\rIHDR"u8)
            || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4)) is 0 or > 1024
            || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4)) is 0 or > 1024
            || !bytes.AsSpan(bytes.Length - 12, 8).SequenceEqual("\0\0\0\0IEND"u8))
            throw new InvalidData("Use um arquivo PNG válido de até 1024 por 1024 pixels.");
        if (!await verifier.CleanAsync(bytes, ct)) throw new InvalidData("A verificação do logotipo impediu o envio.");
        return bytes;
    }

    internal static string SingleLine(string? input, string label, int max, bool required)
    {
        var value = CompanyService.Text(input, label, max, required);
        if (value.Any(char.IsControl)) throw new InvalidData($"{label}: informe o texto em uma linha.");
        return value;
    }

    internal static string ContrastColor(string color)
    {
        var rgb = Convert.ToInt32(color[1..], 16);
        var red = rgb >> 16;
        var green = (rgb >> 8) & 255;
        var blue = rgb & 255;
        static double Linear(int value)
        {
            var channel = value / 255.0;
            return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
        while (0.2126 * Linear(red) + 0.7152 * Linear(green) + 0.0722 * Linear(blue) > 1.05 / 4.5 - 0.05)
        {
            red = (int)(red * 0.93);
            green = (int)(green * 0.93);
            blue = (int)(blue * 0.93);
        }
        return $"#{red:X2}{green:X2}{blue:X2}";
    }
}
