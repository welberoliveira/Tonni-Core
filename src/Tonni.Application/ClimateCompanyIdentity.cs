using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCompanyData(string? Name, string? Document, int Version = 0, ClimateCompanyProvider? Provider = null);
public sealed record ClimateCompanyBrand(string? Name, string? Color, string? Contact, int AppearanceVersion = 0, int Version = 0);
public sealed record ClimateCompanyTechnical(string? Responsible, string? Registration, int Version = 0);
public sealed record ClimateCompanyServiceSettings(string? PreventiveMode, int Version = 0, bool? RequireAttendancePhoto = null,
    bool? RequireCustomerSignature = null, ClimateServiceDeadline[]? Deadlines = null, bool? ShowCustomerMaintenanceSpending = null,
    bool? AcceptQrServiceRequests = null, bool? UseSensorAutomaticOrders = null);
public sealed record ClimateCompanyView(ClimateCompanyData Data, ClimateCompanyBrand Brand, ClimateCompanyTechnical Technical, string? LogoPath,
    ClimateCompanyServiceSettings Service);
public sealed record ClimateDocumentIdentity(ReportBrand? Brand, string? Fingerprint);

public sealed partial class ClimateCompanyIdentity(TonniDb db, Access access, AccessService audit, CompanyService companies, AppearanceService appearance)
{
    public const string Path = "/configuracoes/empresa";
    public const string Title = "Minha empresa";
    public const int LogoLimit = 2 * 1024 * 1024;

    public bool MayEdit => appearance.MayEdit;
    public bool MayConfigureAlarmOrders => MayEdit && access.Current is { } unit && ClimatePermissions.CanConfigureAlarmOrders(unit);

    public void RequireEditor()
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        appearance.RequireEditor();
    }

    public async Task<ClimateCompanyView> ReadAsync(CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        appearance.RequireViewer();
        var company = await db.Companies.AsNoTracking().SingleAsync(row => row.Id == access.CompanyId, ct);
        var brand = await appearance.ReadAsync(ct);
        var record = await db.ClimateCompanyProfiles.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == company.Id, ct);
        return new(new(company.Name, company.TaxId, company.Version, ClimateCompanyProvider.Read(record?.ProviderDetails)),
            new(brand.Version == 0 ? company.Name[..Math.Min(company.Name.Length, 80)] : brand.DisplayName, brand.Color,
                record?.DocumentContact, brand.Version, record?.Version ?? 0),
            new(record?.TechnicalResponsible, record?.ProfessionalRegistration, record?.Version ?? 0), brand.LogoPath,
            new(record?.PreventiveMode ?? ClimatePreventiveModes.Grouped, record?.Version ?? 0,
                record?.RequireAttendancePhoto ?? false, record?.RequireCustomerSignature ?? false,
                ClimateServiceDeadlines.Read(record?.DeadlineRules), record?.ShowCustomerMaintenanceSpending ?? false,
                record?.AcceptQrServiceRequests ?? true, record?.UseSensorAutomaticOrders ?? true));
    }

    public async Task<ClimateReportInput> ReadOrderReportAsync(CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        appearance.RequireViewer();
        var row = await db.ClimateCompanyProfiles.AsNoTracking().Where(item => item.CompanyId == access.CompanyId)
            .Select(item => new { item.OrderReportPolicy, item.Version }).SingleOrDefaultAsync(ct);
        var current = ClimateReportPolicy.Read(row?.OrderReportPolicy);
        var layout = current?.Layout ?? ClimateReportLayout.Default();
        return new(layout.Sections, layout.Footer, current?.DeliveryRevision.HasValue == true, row?.Version ?? 0);
    }

    public async Task<byte[]> PreviewOrderReportAsync(ClimateReportInput input, CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        appearance.RequireViewer();
        var layout = ClimateReportLayout.Normalize(input, 0);
        var identity = await ForDocumentAsync(db, access.CompanyId, ct);
        return ClimateOrderReport.Example(layout, ClimateOrderReport.Brand(identity.Brand, access.Unit.Company));
    }

    public async Task SaveOrderReportAsync(ClimateReportInput input, CancellationToken ct)
    {
        RequireEditor();
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var record = await LockedProfileAsync(input.Version, ct);
        var previous = ClimateReportPolicy.Read(record.OrderReportPolicy);
        var changed = ClimateReportLayout.Normalize(input, (previous?.Layout.Revision ?? 0) + 1);
        if (changed.IncludesValue)
        {
            access.Require(Permission.Finance);
            if (!access.Units.Any(unit => unit.CompanyId == access.CompanyId && unit.IsHeadquarters && unit.Administrator
                && unit.Active && unit.Can(Permission.Finance))) throw new AccessDenied();
        }
        if (input.Automatic)
        {
            ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersRead);
            access.Require(Permission.Clients);
        }
        var owner = input.Automatic ? access.User.Id : (Guid?)null;
        var sameDelivery = previous?.DeliveryOwner == owner;
        if (!sameDelivery || previous is null || !previous.Layout.Sections.SequenceEqual(changed.Sections) || previous.Layout.Footer != changed.Footer)
        {
            var delivery = owner is null ? null : sameDelivery ? previous?.DeliveryRevision : Guid.NewGuid();
            record.OrderReportPolicy = new ClimateReportPolicy(changed, owner, delivery).Serialize();
            Store(record, "clima.relatorio_os_configurar");
            await db.SaveChangesAsync(ct);
        }
        if (own is not null) await own.CommitAsync(ct);
    }

    public async Task<ClimateQuoteStyleInput> ReadQuoteStyleAsync(CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        appearance.RequireViewer();
        var row = await db.ClimateCompanyProfiles.AsNoTracking().Where(item => item.CompanyId == access.CompanyId)
            .Select(item => new { item.QuoteStyle, item.Version }).SingleOrDefaultAsync(ct);
        return new(row?.QuoteStyle ?? ClimateQuotePresentation.Institutional, row?.Version ?? 0);
    }

    public async Task SaveQuoteStyleAsync(ClimateQuoteStyleInput input, CancellationToken ct)
    {
        RequireEditor();
        if (input.Style is not (ClimateQuotePresentation.Institutional or ClimateQuotePresentation.Strong))
            throw new InvalidData("Selecione um estilo de orçamento disponível.");
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var record = await LockedProfileAsync(input.Version, ct);
        if (input.Style != (record.QuoteStyle ?? ClimateQuotePresentation.Institutional))
        {
            record.QuoteStyle = input.Style;
            Store(record, "clima.orcamento_estilo_configurar");
            await db.SaveChangesAsync(ct);
        }
        if (own is not null) await own.CommitAsync(ct);
    }

    // Both callers have already authorized the quotation and its company.
    internal static async Task<ClimateQuotePresentation> QuotePresentationAsync(TonniDb db, Guid company, string fallbackColor, CancellationToken ct)
    {
        var row = await db.Companies.AsNoTracking().Where(item => item.Id == company)
            .Select(item => new
            {
                Style = db.ClimateCompanyProfiles.Where(profile => profile.CompanyId == item.Id).Select(profile => profile.QuoteStyle).SingleOrDefault(),
                Color = db.CompanyAppearances.Where(brand => brand.CompanyId == item.Id).Select(brand => brand.Color).SingleOrDefault(),
                Provider = db.ClimateCompanyProfiles.Where(profile => profile.CompanyId == item.Id).Select(profile => profile.ProviderDetails).SingleOrDefault(),
                item.Name, item.TaxId
            }).SingleAsync(ct);
        var identification = ClimateCompanyProvider.Read(row.Provider)?.Identification(row.Name, row.TaxId);
        return new(row.Style ?? ClimateQuotePresentation.Institutional, row.Color ?? fallbackColor, identification);
    }

    public async Task SaveDataAsync(ClimateCompanyData input, CancellationToken ct)
    {
        RequireEditor();
        var name = AppearanceService.SingleLine(input.Name, "Razão social", 150, required: true);
        var provider = input.Provider is null ? null : ClimateCompanyProvider.Normalize(input.Provider);
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockCompanyAsync(db, access.CompanyId, ct)) throw new AccessDenied();
        try { await companies.UpdateCompanyAsync(name, input.Document, input.Version, ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit("Este documento já foi cadastrado em Climatização."); }
        if (input.Provider is not null)
        {
            var record = await db.ClimateCompanyProfiles.SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId, ct)
                ?? new ClimateCompanyProfile { CompanyId = access.CompanyId };
            if (record.ProviderDetails != provider)
            {
                record.ProviderDetails = provider;
                Store(record, "clima.empresa_identificacao_documental");
                await db.SaveChangesAsync(ct);
            }
        }
        if (own is not null) await own.CommitAsync(ct);
    }

    public async Task SaveBrandAsync(ClimateCompanyBrand input, Upload? logo, bool removeLogo, CancellationToken ct)
    {
        RequireEditor();
        var contact = AppearanceService.SingleLine(input.Contact, "Contato nos documentos", 110, required: false);
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var record = await LockedProfileAsync(input.Version, ct);
        await appearance.SaveClimateBrandAsync(input.Name, input.Color, input.AppearanceVersion, logo, removeLogo, ct);
        record.DocumentContact = contact;
        Store(record, "clima.empresa_marca");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
    }

    public async Task SaveTechnicalAsync(ClimateCompanyTechnical input, CancellationToken ct)
    {
        RequireEditor();
        var responsible = AppearanceService.SingleLine(input.Responsible, "Responsável técnico", 150, required: false);
        var registration = AppearanceService.SingleLine(input.Registration, "Registro profissional", 100, required: false);
        if ((responsible.Length == 0) != (registration.Length == 0))
            throw new InvalidData("Informe o nome e o registro juntos ou deixe os dois campos em branco.");
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var record = await LockedProfileAsync(input.Version, ct);
        record.TechnicalResponsible = responsible;
        record.ProfessionalRegistration = registration;
        Store(record, "clima.empresa_responsavel_tecnico");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
    }

    public async Task SaveServiceAsync(ClimateCompanyServiceSettings input, CancellationToken ct)
    {
        RequireEditor();
        var mode = ClimatePreventiveModes.Validate(input.PreventiveMode, allowCompanyDefault: false);
        var deadlines = input.Deadlines is null ? null : ClimateServiceDeadlines.Normalize(input.Deadlines);
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var record = await LockedProfileAsync(input.Version, ct);
        if (input.ShowCustomerMaintenanceSpending is bool show && record.ShowCustomerMaintenanceSpending != show)
        {
            access.Require(Permission.Finance);
            record.ShowCustomerMaintenanceSpending = show;
            audit.Log(record.CompanyId, "clima.espaco_gastos_configurar", detail: show ? "Exibição habilitada." : "Exibição desabilitada.");
        }
        if (input.AcceptQrServiceRequests is bool acceptQr && record.AcceptQrServiceRequests != acceptQr)
        {
            if (!ClimateQrRequests.CanManage(access.Unit)) throw new AccessDenied();
            record.AcceptQrServiceRequests = acceptQr;
            audit.Log(record.CompanyId, "clima.atendimento_qr_configurar", detail: acceptQr ? "Recebimento habilitado." : "Recebimento suspenso.");
        }
        if (input.UseSensorAutomaticOrders is bool useRules && (record.UseSensorAutomaticOrders ?? true) != useRules)
        {
            if (!MayConfigureAlarmOrders) throw new AccessDenied();
            record.UseSensorAutomaticOrders = useRules;
            audit.Log(record.CompanyId, "clima.empresa_os_automatica_configurar",
                detail: useRules ? "Regras automáticas dos sensores habilitadas." : "Regras automáticas dos sensores desabilitadas.");
        }
        record.PreventiveMode = mode;
        if (input.RequireAttendancePhoto.HasValue) record.RequireAttendancePhoto = input.RequireAttendancePhoto.Value;
        if (input.RequireCustomerSignature.HasValue) record.RequireCustomerSignature = input.RequireCustomerSignature.Value;
        if (input.Deadlines is not null) record.DeadlineRules = deadlines;
        Store(record, "clima.empresa_atendimento");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
    }

    internal static async Task<string> ReadPreventiveModeAsync(TonniDb db, Guid company, CancellationToken ct) =>
        await db.ClimateCompanyProfiles.AsNoTracking().Where(row => row.CompanyId == company).Select(row => row.PreventiveMode)
            .SingleOrDefaultAsync(ct) ?? ClimatePreventiveModes.Grouped;

    private async Task<ClimateCompanyProfile> LockedProfileAsync(int version, CancellationToken ct)
    {
        if (!await DbScope.LockCompanyAsync(db, access.CompanyId, ct)) throw new AccessDenied();
        var record = await db.ClimateCompanyProfiles.SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId, ct);
        if (version != (record?.Version ?? 0)) throw new ConcurrentEdit();
        return record ?? new() { CompanyId = access.CompanyId };
    }

    private void Store(ClimateCompanyProfile record, string action)
    {
        if (db.Entry(record).State == EntityState.Detached) db.ClimateCompanyProfiles.Add(record);
        else record.Version++;
        audit.Log(record.CompanyId, action);
    }

    internal static async Task<ClimateCompanyTechnical?> ReadTechnicalAsync(TonniDb db, Guid company, CancellationToken ct) =>
        await db.ClimateCompanyProfiles.AsNoTracking().Where(row => row.CompanyId == company)
            .Select(row => new ClimateCompanyTechnical(row.TechnicalResponsible, row.ProfessionalRegistration, row.Version))
            .SingleOrDefaultAsync(ct);

    // Document callers pass the company of a record they have already authorized.
    public static async Task<ClimateDocumentIdentity> ForDocumentAsync(TonniDb db, Guid company, CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") return new(null, null);
        var appearance = await (from issuer in db.Companies.AsNoTracking().IgnoreQueryFilters()
                                join brand in db.CompanyAppearances.AsNoTracking().IgnoreQueryFilters()
                                    on issuer.Id equals brand.CompanyId into brands
                                from brand in brands.DefaultIfEmpty()
                                join profile in db.ClimateCompanyProfiles.AsNoTracking().IgnoreQueryFilters()
                                    on issuer.Id equals profile.CompanyId into profiles
                                from profile in profiles.DefaultIfEmpty()
                                where issuer.Id == company
                                select new
                                {
                                    issuer.Name, issuer.TaxId, DisplayName = brand == null ? null : brand.DisplayName,
                                    Color = brand == null ? null : brand.Color, Logo = brand == null ? null : brand.Logo,
                                    Contact = profile == null ? "" : profile.DocumentContact,
                                    Provider = profile == null ? null : profile.ProviderDetails
                                }).SingleOrDefaultAsync(ct);
        if (appearance is null) return new(null, null);
        var identification = ClimateCompanyProvider.Read(appearance.Provider)?.Identification(appearance.Name, appearance.TaxId);
        if (appearance.DisplayName is null && identification is null) return new(null, null);
        var fingerprint = Fingerprint(new
        {
            appearance.DisplayName, appearance.Color, appearance.Contact,
            Logo = appearance.Logo is null ? null : Convert.ToHexString(SHA256.HashData(appearance.Logo))
        });
        if (identification is not null) fingerprint = Fingerprint(new { fingerprint, identification });
        var logo = appearance.Logo is null ? null : ReportImage.Normalize(appearance.Logo, 320);
        var color = ReportColor.Parse(appearance.Color ?? Products.Find("climatizacao")!.Color) ?? new ReportColor(13, 93, 115);
        return new(new(appearance.DisplayName ?? appearance.Name, color, appearance.Contact, logo, Identification: identification), fingerprint);

        static string Fingerprint<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    }
}
