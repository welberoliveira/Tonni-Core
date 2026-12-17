using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopAccountView(string Company, string Branch, string Account, string Login, string Role, bool Active,
    long RecordedSignIns, int LogoVersion, string? LogoUrl, bool MayEditLogo);

public sealed class WorkshopCompanyAccount(TonniDb db, Access access, AccessService audit, FileVerification verifier, Product product,
    SolarPlanPortal? plan = null)
{
    public const string Path = "/conta/meus-dados";
    public const string Title = "Meus dados";
    public const int LogoLimit = 2 * 1024 * 1024;
    public const string LogoApi = "/api/v1" + Path + "/logotipo";
    public static bool Supports(string? segment) => segment is "extintores" or "agua-e-gas";
    public bool Water => product.Slug == "agua-e-gas";

    public async Task<WorkshopAccountView> ReadAsync(CancellationToken ct)
    {
        EnsureProduct();
        var unit = access.Unit;
        var user = access.User;
        var login = await db.Credentials.AsNoTracking().Where(row => row.AccountId == user.Id)
            .Select(row => row.Login).SingleAsync(ct);
        var signIns = await db.IdentityAudits.AsNoTracking().LongCountAsync(row => row.AccountId == user.Id && row.Result == "permitida"
            && (row.Action == "entrada" || row.Action == "segundo_fator.configurar"), ct);
        var brand = Water
            ? await WaterDocumentBrand.Revisions(db, unit.CompanyId).AsNoTracking().Select(row => new { row.Version, HasLogo = row.Logo != null }).FirstOrDefaultAsync(ct)
            : await db.WorkshopDocumentIdentities.AsNoTracking().Where(row => row.CompanyId == unit.CompanyId)
                .Select(row => new { row.Version, HasLogo = row.Logo != null }).SingleOrDefaultAsync(ct);
        var active = Water ? unit.Active : await (plan ?? throw new InvalidOperationException("Configure o plano de Extintores."))
            .MayUseExtinguisherOperationsAsync(ct);
        return new(unit.Company, unit.Branch, user.Name, login, unit.Role, active, signIns, brand?.Version ?? 0,
            brand?.HasLogo == true ? $"{product.Prefix}{LogoApi}/{unit.CompanyId:D}/{brand.Version}" : null, access.CanManageCompany);
    }

    public async Task<byte[]> LogoAsync(Guid company, int version, CancellationToken ct)
    {
        EnsureProduct();
        if (company != access.CompanyId) throw new MissingRecord();
        if (Water)
        {
            var current = await WaterDocumentBrand.Revisions(db, company).AsNoTracking()
                .Select(row => new { row.Version, row.Logo }).FirstOrDefaultAsync(ct);
            return current?.Version == version ? current.Logo ?? throw new MissingRecord() : throw new MissingRecord();
        }
        return await db.WorkshopDocumentIdentities.AsNoTracking()
            .Where(row => row.CompanyId == company && row.Version == version).Select(row => row.Logo).SingleOrDefaultAsync(ct)
            ?? throw new MissingRecord();
    }

    public void RequireEditor()
    {
        EnsureProduct();
        if (!access.CanManageCompany) throw new AccessDenied();
    }

    public Task SaveLogoAsync(int version, Upload file, CancellationToken ct) => ChangeAsync(version, file, ct);

    public Task RemoveLogoAsync(int version, CancellationToken ct) => ChangeAsync(version, null, ct);

    private async Task ChangeAsync(int version, Upload? file, CancellationToken ct)
    {
        RequireEditor();
        var image = file is null ? null : await NormalizeAsync(file, ct);
        var company = access.CompanyId;
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockCompanyAsync(db, company, ct)) throw new MissingRecord();
        if (Water)
        {
            await SaveWaterRevisionAsync(company, version, image, ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return;
        }
        var row = await db.WorkshopDocumentIdentities.SingleOrDefaultAsync(item => item.CompanyId == company, ct);
        if (version != (row?.Version ?? 0)) throw new ConcurrentEdit();
        if (row is null)
        {
            if (image is null) return;
            row = new() { CompanyId = company };
            db.WorkshopDocumentIdentities.Add(row);
        }
        else
        {
            if (row.Logo is null && image is null) return;
            row.Version++;
        }
        row.Logo = image;
        audit.Log(company, image is null ? "oficina.logo_documentos_retirar" : "oficina.logo_documentos_salvar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private async Task SaveWaterRevisionAsync(Guid company, int version, byte[]? image, CancellationToken ct)
    {
        var previous = await WaterDocumentBrand.Revisions(db, company).AsNoTracking()
            .Select(row => new { row.Version, HasLogo = row.Logo != null }).FirstOrDefaultAsync(ct);
        if (version != (previous?.Version ?? 0)) throw new ConcurrentEdit();
        if (image is null && previous?.HasLogo != true) return;
        db.WaterDocumentBrandRevisions.Add(new()
        {
            CompanyId = company, Version = version + 1, ActorId = access.User.Id, Created = DateTimeOffset.UtcNow, Logo = image
        });
        audit.Log(company, image is null ? "agua.logo_documentos_retirar" : "agua.logo_documentos_salvar");
        await db.SaveChangesAsync(ct);
    }

    private async Task<byte[]> NormalizeAsync(Upload file, CancellationToken ct)
    {
        if (file.Length is < 45 or > LogoLimit) throw new InvalidData("Envie uma imagem PNG ou JPG de até 2 MB.");
        var bytes = new byte[(int)file.Length];
        try { await file.Content.ReadExactlyAsync(bytes, ct); }
        catch (EndOfStreamException) { throw new InvalidData("O arquivo de logotipo está incompleto."); }
        if (await file.Content.ReadAsync(new byte[1], ct) != 0
            || FileVerification.MediaType(file.Name, bytes) is not ("image/png" or "image/jpeg"))
            throw new InvalidData("Use um arquivo PNG ou JPG válido.");
        if (!await verifier.CleanAsync(bytes, ct)) throw new InvalidData("A imagem não passou na verificação de arquivos.");
        var logo = ReportImage.NormalizeLogo(bytes, 1024);
        if (logo is null || logo.Length > LogoLimit)
            throw new InvalidData("Confira o arquivo e reduza as dimensões da imagem antes de reenviar.");
        return logo;
    }

    public static async Task<ReportBrand?> DocumentBrandAsync(TonniDb db, Guid company, string name, CancellationToken ct)
    {
        if (db.ProductSlug != "extintores") return null;
        var bytes = await db.WorkshopDocumentIdentities.AsNoTracking().Where(row => row.CompanyId == company)
            .Select(row => row.Logo).SingleOrDefaultAsync(ct);
        return bytes is not null && ReportImage.Normalize(bytes, 600) is { } logo
            ? new(name, new(25, 73, 121), "", logo, new(225, 114, 55))
            : null;
    }

    private void EnsureProduct()
    {
        if (!Supports(product.Slug)) throw new MissingRecord();
    }
}
