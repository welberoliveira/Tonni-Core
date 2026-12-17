using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarMetaPublications(SolarMetaAsset Page, SolarMetaPublication[] Rows, string? Next);
public sealed record SolarMetaFormOffer(string Name, string Ticket);
public sealed record SolarMetaFormChoices(SolarMetaAsset Page, SolarMetaFormOffer[] Rows, string? Next);
public sealed record SolarMetaLeadOffer(string Name, string? Email, string? Phone, DateTimeOffset Submitted, string? Ticket, string? ExistingCode);
public sealed record SolarMetaLeadPreview(string Form, SolarMetaLeadOffer[] Rows, string? Next);
public sealed record SolarMetaImport(string[]? Selection);
public sealed record SolarMetaLeadListRow(Guid Id, ushort Number, string Name, string Form, DateTimeOffset Submitted, Guid? Opportunity, bool Archived)
{
    public string Code => RecordCode.Format(Number, "LM");
    public string Status => Opportunity.HasValue ? "Encaminhado" : Archived ? "Arquivado" : "Em triagem";
}
public sealed record SolarMetaLeadDetail(SolarMetaLeadListRow Record, string? Email, string? Phone, DateTimeOffset Imported, int Version)
{
    public string OpportunityContact
    {
        get
        {
            var combined = string.Join(" · ", new[] { Phone, Email }.OfType<string>());
            return combined.Length <= 160 ? combined : Phone ?? "";
        }
    }
}

public sealed partial class SolarMetaConnections
{
    public const string PostsPath = "/marketing/publicacoes";
    public const string PostsTitle = "Publicações do Facebook";
    public const string InboxPath = "/marketing/contatos-meta";
    public const string InboxTitle = "Contatos de anúncios";
    private static readonly TimeSpan ReviewLifetime = TimeSpan.FromMinutes(10);
    private const int InboxSize = 25;
    private sealed record Contact(string? Email, string? Phone);
    private sealed record Capture(string FormName, SolarMetaRemoteLead Lead);

    public static bool CanReadPublications(AllowedUnit unit) => unit.Can(Permission.Operations);
    public static bool CanManageInbox(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations) && unit.Can(Permission.Clients);

    public async Task<SolarMetaPublications> PublicationsAsync(string? after, CancellationToken ct)
    {
        EnsureProduct();
        if (!CanReadPublications(access.Unit)) throw new AccessDenied();
        var (current, page) = await ReadPageAsync(ct);
        var cursor = DecodeCursor(after, ReviewProtector(current.Version, page.Id, "Publicações"));
        var pageToken = await client.PageCredentialAsync(OpenCredential(current), page.Id, ct);
        var response = await client.PublicationsAsync(pageToken, page.Id, cursor, ct);
        audit.Log(access.BranchId, "solar.meta_publicacoes_consultar");
        await db.SaveChangesAsync(ct);
        return new(page, response.Rows, EncodeCursor(response.Next, ReviewProtector(current.Version, page.Id, "Publicações")));
    }

    public async Task<SolarMetaFormChoices> FormsAsync(string? after, CancellationToken ct)
    {
        RequireInbox();
        var (current, page) = await ReadPageAsync(ct);
        var scope = ReviewProtector(current.Version, page.Id, "Formulários");
        var cursor = DecodeCursor(after, scope);
        var credential = await client.PageCredentialAsync(OpenCredential(current), page.Id, ct);
        var forms = await client.LeadFormsAsync(credential, page.Id, cursor, ct);
        var formProof = ReviewProtector(current.Version, page.Id, "Formulário");
        audit.Log(access.BranchId, "solar.meta_formularios_consultar");
        await db.SaveChangesAsync(ct);
        return new(page, forms.Rows.Select(row => new SolarMetaFormOffer(row.Name, Seal(row, formProof))).ToArray(), EncodeCursor(forms.Next, scope));
    }

    public async Task<SolarMetaLeadPreview> PreviewLeadsAsync(string form, string? after, CancellationToken ct)
    {
        RequireInbox();
        var (current, page) = await ReadPageAsync(ct);
        var selected = Unseal<SolarMetaAsset>(form, ReviewProtector(current.Version, page.Id, "Formulário"));
        var scope = ReviewProtector(current.Version, page.Id, "Lotes", selected.Id);
        var cursor = DecodeCursor(after, scope);
        var credential = await client.PageCredentialAsync(OpenCredential(current), page.Id, ct);
        var snapshot = await client.FormLeadsAsync(credential, selected.Id, cursor, ct);
        var ids = snapshot.Rows.Select(item => item.Id).ToArray();
        var already = await ScopedLeads().AsNoTracking().Where(row => row.FacebookPage == page.Id && ids.Contains(row.ExternalId))
            .Select(row => new { row.ExternalId, row.Number }).ToDictionaryAsync(row => row.ExternalId, row => row.Number, ct);
        var capture = ReviewProtector(current.Version, page.Id, "Contato");
        var offers = snapshot.Rows.Select(item => already.TryGetValue(item.Id, out var number)
            ? new SolarMetaLeadOffer(item.Name, item.Email, item.Phone, item.Submitted, null, RecordCode.Format(number, "LM"))
            : new SolarMetaLeadOffer(item.Name, item.Email, item.Phone, item.Submitted, Seal(new Capture(selected.Name, item), capture), null)).ToArray();
        audit.Log(access.BranchId, "solar.meta_contatos_consultar");
        await db.SaveChangesAsync(ct);
        return new(selected.Name, offers, EncodeCursor(snapshot.Next, scope));
    }

    public async Task<SolarMetaLeadListRow[]> ImportAsync(SolarMetaImport input, CancellationToken ct)
    {
        RequireInbox();
        if (input.Selection is not { Length: >= 1 and <= 20 }) throw new InvalidData("Selecione de um a vinte contatos para importar.");
        await using var transaction = await CheckImportScopeAsync(ct);
        var (current, page) = await ReadPageAsync(ct);
        var proof = ReviewProtector(current.Version, page.Id, "Contato");
        var captures = input.Selection.Select(item => Unseal<Capture>(item, proof)).DistinctBy(item => item.Lead.Id).ToArray();
        var ids = captures.Select(item => item.Lead.Id).ToArray();
        var existing = await ScopedLeads().Where(row => row.FacebookPage == page.Id && ids.Contains(row.ExternalId))
            .ToDictionaryAsync(row => row.ExternalId, ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var item in captures.Where(item => !existing.ContainsKey(item.Lead.Id)))
        {
            var source = item.Lead;
            var record = new SolarMetaLead
            {
                CompanyId = access.CompanyId, BranchId = access.BranchId, FacebookPage = page.Id, ExternalId = source.Id,
                FormId = source.Form, Name = source.Name, FormName = item.FormName, Submitted = source.Submitted,
                Imported = now, ImportedBy = access.User.Id
            };
            record.Contact = ContactProtector(record.Id).Protect(JsonSerializer.Serialize(new Contact(source.Email, source.Phone)));
            db.SolarMetaLeads.Add(record);
            existing.Add(source.Id, record);
            audit.Log(record.Id, "solar.meta_contato_importar");
        }
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return captures.Select(item => LeadRow(existing[item.Lead.Id])).ToArray();
    }

    public async Task<SolarPage<SolarMetaLeadListRow>> ListInboxAsync(string? search, string? status, int page, CancellationToken ct)
    {
        RequireInbox();
        var text = CompanyService.Text(search, "Busca", 150, false);
        var number = RecordCode.Parse(text, "LM");
        var query = ScopedLeads().AsNoTracking();
        query = status switch
        {
            null or "" or "triagem" => query.Where(row => !row.Archived && row.OpportunityId == null),
            "encaminhados" => query.Where(row => row.OpportunityId != null),
            "arquivados" => query.Where(row => row.Archived),
            "todos" => query,
            _ => throw new InvalidData("Selecione uma situação válida de contato.")
        };
        if (text.Length > 0) query = query.Where(row => row.Name.Contains(text) || row.FormName.Contains(text) || row.Number == number);
        var records = await query.OrderByDescending(row => row.Number).Skip((Math.Clamp(page, 1, 2000) - 1) * InboxSize)
            .Take(InboxSize + 1).Select(row => new SolarMetaLeadListRow(row.Id, row.Number, row.Name, row.FormName, row.Submitted, row.OpportunityId, row.Archived))
            .ToArrayAsync(ct);
        audit.Log(access.BranchId, "solar.meta_caixa_consultar");
        await db.SaveChangesAsync(ct);
        return new(records.Take(InboxSize).ToArray(), records.Length > InboxSize);
    }

    public async Task<SolarMetaLeadDetail> ReadLeadAsync(Guid id, CancellationToken ct)
    {
        RequireInbox();
        var record = await ScopedLeads().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        Contact contact;
        try { contact = JsonSerializer.Deserialize<Contact>(ContactProtector(id).Unprotect(record.Contact))!; }
        catch (CryptographicException) { throw new InvalidData("O chaveiro de Energia Solar não abriu os dados deste contato."); }
        audit.Log(id, "solar.meta_contato_consultar");
        await db.SaveChangesAsync(ct);
        return new(LeadRow(record), contact.Email, contact.Phone, record.Imported, record.Version);
    }

    public async Task SetLeadArchivedAsync(Guid id, int version, bool archived, CancellationToken ct)
    {
        RequireInbox();
        await using var transaction = await CheckImportScopeAsync(ct);
        var record = await ScopedLeads().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (record.Version != version) throw new ConcurrentEdit();
        if (record.OpportunityId.HasValue) throw new InvalidData("Gerencie o contato encaminhado na oportunidade vinculada.");
        if (record.Archived == archived) return;
        record.Archived = archived;
        record.Version++;
        audit.Log(id, archived ? "solar.meta_contato_arquivar" : "solar.meta_contato_restaurar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    public async Task<Guid> ConvertLeadAsync(Guid id, int version, SolarOpportunityInput input, SolarSales sales, CancellationToken ct)
    {
        RequireInbox();
        await using var transaction = await CheckImportScopeAsync(ct);
        var record = await ScopedLeads().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (record.OpportunityId is Guid existing) return existing;
        if (record.Archived) throw new InvalidData("Restaure o contato antes de encaminhar ao CRM.");
        if (record.Version != version) throw new ConcurrentEdit();
        var opportunity = await sales.SaveOpportunityAsync(null, input with { Operation = record.Id, Origin = SolarEngineering.Campaign }, ct);
        record.OpportunityId = opportunity;
        record.Version++;
        audit.Log(id, "solar.meta_contato_encaminhar");
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return opportunity;
    }

    private async Task<(SolarMetaConnection Connection, SolarMetaAsset Page)> ReadPageAsync(CancellationToken ct)
    {
        var current = await Current(write: false).SingleOrDefaultAsync(ct);
        return current is not null && View(current).Selection.Page is { } page
            ? (current, page) : throw new InvalidData("Vincule uma página do Facebook na Conexão Meta desta filial.");
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> CheckImportScopeAsync(CancellationToken ct)
    {
        var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        try
        {
            var grants = await LockGrantsAsync(ct);
            if (!grants.Contains(Permission.Clients, StringComparer.Ordinal)) throw new AccessDenied();
            return transaction;
        }
        catch
        {
            if (transaction is not null) await transaction.DisposeAsync();
            throw;
        }
    }

    private IQueryable<SolarMetaLead> ScopedLeads() => db.SolarMetaLeads
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private static SolarMetaLeadListRow LeadRow(SolarMetaLead item) =>
        new(item.Id, item.Number, item.Name, item.FormName, item.Submitted, item.OpportunityId, item.Archived);

    private void RequireInbox()
    {
        EnsureProduct();
        if (!CanManageInbox(access.Unit)) throw new AccessDenied();
    }

    private IDataProtector ContactProtector(Guid id) => ConnectionProtector().CreateProtector("Dados do contato", id.ToString("D"));

    private ITimeLimitedDataProtector ReviewProtector(int version, string page, string purpose, string? record = null) =>
        ConnectionProtector().CreateProtector("Consulta de página", access.User.Id.ToString("D"), page,
            version.ToString(System.Globalization.CultureInfo.InvariantCulture), purpose, record ?? "").ToTimeLimitedDataProtector();

    private static string Seal<T>(T value, ITimeLimitedDataProtector protector) => protector.Protect(JsonSerializer.Serialize(value), ReviewLifetime);
    private static T Unseal<T>(string raw, ITimeLimitedDataProtector protector)
    {
        if (raw is not { Length: > 0 and <= 5500 }) throw new InvalidData("Refaça a consulta à Meta antes de prosseguir.");
        try { return JsonSerializer.Deserialize<T>(protector.Unprotect(raw))!; }
        catch (CryptographicException) { throw new InvalidData("A consulta à Meta expirou ou pertence a outra conexão. Consulte novamente."); }
    }

    private static string? EncodeCursor(string? cursor, ITimeLimitedDataProtector protector) =>
        cursor is null ? null : Seal(cursor, protector);
    private static string? DecodeCursor(string? cursor, ITimeLimitedDataProtector protector) =>
        cursor is null ? null : Unseal<string>(cursor, protector);
}
