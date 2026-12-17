using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Xml;
using System.Xml.Schema;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record EsocialCertificateSettings(string? File, string? Password, string? Transmitter);
public sealed record EsocialCertificateOutcome(string Result, string Detail, string Fingerprint = "", DateTimeOffset? Expires = null);

public sealed class SstEsocialExecution(Func<SstEsocialProfile, EsocialCertificateSettings> secrets, string? schemaPath,
    SstEsocialEventXml? eventXml = null, IDataProtectionProvider? protection = null,
    Func<string, string, X509Certificate2, CancellationToken, string?, Task<EsocialResult>>? transport = null)
{
    private sealed record DispatchContext(EsocialDispatch Input, Membership Actor, SstEsocialEvent? Record,
        SstEsocialProfile Profile, SstEsocialCheck Check);

    public static string ConfigurationKey(SstEsocialProfile item)
    {
        var environment = item.Environment == IntegrationCatalog.Testing ? "homologacao" : "producao";
        return $"Tonni:Esocial:Credentials:{item.CompanyId:D}:{item.BranchId:D}:{item.EmployerId:D}:{environment}:{item.Reference}";
    }

    public EsocialCertificateOutcome Inspect(SstEsocialProfile profile, DateTimeOffset now)
    {
        using var certificate = Open(profile, now, out var result);
        return result;
    }

    private X509Certificate2? Open(SstEsocialProfile profile, DateTimeOffset now, out EsocialCertificateOutcome result)
    {
        var material = secrets(profile);
        if (string.IsNullOrWhiteSpace(material.File) || !File.Exists(material.File))
        {
            result = Missing("Cadastre a referência no cofre do servidor para este empregador, filial e ambiente.");
            return null;
        }
        if (Esocial.NormalizeDocument(material.Transmitter) != profile.Transmitter)
        {
            result = Missing("O documento do transmissor configurado no servidor diverge do perfil.");
            return null;
        }
        if (schemaPath is null || !File.Exists(schemaPath))
        {
            result = Missing("Disponibilize o esquema XSD de envio no servidor.");
            return null;
        }
        try { Esocial.BatchSchema(schemaPath); }
        catch (Exception error) when (error is XmlException or XmlSchemaException or IOException or UnauthorizedAccessException)
        {
            result = Missing("O arquivo XSD não pôde ser lido como esquema de envio de lotes.");
            return null;
        }
        X509Certificate2 certificate;
        try { certificate = X509CertificateLoader.LoadPkcs12FromFile(material.File, material.Password, X509KeyStorageFlags.EphemeralKeySet); }
        catch (Exception error) when (error is CryptographicException or IOException or UnauthorizedAccessException)
        {
            result = Missing("O servidor não conseguiu abrir o certificado A1. Confira o arquivo e a senha no cofre.");
            return null;
        }
        var expires = new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero);
        if (!certificate.HasPrivateKey || certificate.NotBefore.ToUniversalTime() > now.UtcDateTime || expires <= now
            || DateOnly.FromDateTime(expires.UtcDateTime.AddHours(-3)) < profile.ValidUntil)
        {
            certificate.Dispose();
            result = Missing("Verifique a chave privada, o período do certificado e a validade declarada no perfil.");
            return null;
        }
        result = new(SstEsocialProfiles.LocalReady, "Arquivo A1, chave privada, validade, transmissor cadastrado e esquema conferidos no servidor.",
            certificate.GetCertHashString(HashAlgorithmName.SHA256), expires);
        return certificate;
    }

    public async Task ProcessCheckAsync(TonniDb db, QueuedJob job, CancellationToken ct)
    {
        var check = await SstEsocialProfiles.Scope(db.SstEsocialChecks.IgnoreQueryFilters(), job.CompanyId, job.BranchId)
            .SingleAsync(row => row.Id == job.Id, ct);
        var profile = await SstEsocialProfiles.Scope(db.SstEsocialProfiles.IgnoreQueryFilters().AsNoTracking(), job.CompanyId, job.BranchId)
            .SingleAsync(row => row.Id == check.ProfileId, ct);
        var now = DateTimeOffset.UtcNow;
        if (check.Finished is null)
        {
            var employer = await SstEsocialProfiles.Employers(db, job.CompanyId, job.BranchId)
                .SingleAsync(row => row.Id == profile.EmployerId, ct);
            EsocialCertificateOutcome result;
            if (!profile.Active || profile.Version != check.ProfileVersion)
                result = new(IntegrationCatalog.Replaced, "O cadastro foi atualizado ou arquivado antes da conferência.");
            else if ((await MembershipAsync(db, job, check.ActorId, ct))?.Role != Roles.Administrator)
                result = new(IntegrationCatalog.Revoked, "A autorização do solicitante mudou antes da conferência.");
            else if (profile.ValidUntil < SstEsocialProfiles.Today || !employer.Active || !Esocial.MatchesEmployer(profile.Registration, employer.Document))
                result = Missing("O documento do empregador, o vínculo ativo ou a vigência do perfil precisam de revisão.");
            else result = Inspect(profile, now);
            check.Result = result.Result;
            check.Detail = result.Detail;
            check.Fingerprint = result.Fingerprint;
            check.CertificateExpiry = result.Expires;
            check.Finished = now;
        }
        job.Attempts++;
        job.Done = now;
        job.LastError = null;
        await db.SaveChangesAsync(ct);
    }

    public async Task<string> SendAsync(TonniDb db, QueuedJob job, CancellationToken ct)
    {
        if (job.Kind is not ("esocial.envio" or "esocial.consulta")) throw new EsocialProfileChanged();
        var (input, actor, record, profile, check) = await ResolveDispatchAsync(db, job, ct);
        using var certificate = OpenChecked(profile, check);
        var payload = input.Input;
        var revision = record is null ? null : await TrackedRevisionAsync(db, job, input.Revision, ct) ?? throw new EsocialProfileChanged();
        if (revision is not null)
        {
            if (revision.EventId != record!.Id || revision.Number != record.CurrentRevision) throw new EsocialProfileChanged();
            if (job.Kind == "esocial.envio")
            {
                if (revision.SendJobId != job.Id || revision.Status != SstEsocialEvents.Queued || protection is null || eventXml is null)
                    throw new EsocialProfileChanged();
                var access = DispatchAccess(job, actor, new Account { Id = input.RequestedBy });
                try
                {
                    var source = await ReadDispatchSourceAsync(db, access, record, revision, ct);
                    var validated = eventXml.Validate(SstEsocialEvents.Unprotect(protection, revision, revision.Xml), record, source,
                        SstEsocialEvents.Unprotect(protection, revision, revision.WorkerDocument), revision.PreviousReceipt, profile);
                    await SstEsocialEvents.EnsureSeparateEndingAsync(db, record, validated.Packet, ct);
                    if (validated.Id != revision.XmlId) throw new EsocialProfileChanged();
                    payload = Esocial.CreateBatch(profile, validated.Id, validated.Packet);
                }
                catch (Exception error) when (error is MissingRecord or InvalidData or ConcurrentEdit or EsaFormatException or CryptographicException) { throw new EsocialProfileChanged(); }
            }
            else if (revision.Status != SstEsocialEvents.Pending || revision.Protocol != payload || !await LinkedAsync(db, job, revision, ct))
                throw new EsocialProfileChanged();
        }
        if (job.Kind == "esocial.envio") Esocial.ReadBatch(payload, profile, schemaPath!);
        var result = await (transport ?? Esocial.SendAsync)(job.Kind, payload, certificate, ct, revision?.XmlId);
        if (revision is not null) ApplyResult(job, revision, result);
        return JsonSerializer.Serialize(new { order = input.Order, result });
    }

    public async Task ProcessSignatureAsync(TonniDb db, QueuedJob job, CancellationToken ct)
    {
        if (job.Kind != SstEsocialEvents.SignatureJob) throw new EsocialProfileChanged();
        if (job.Done.HasValue || job.Failed.HasValue) return;
        string note;
        job.Attempts++;
        try
        {
            await SignRevisionAsync(db, job, ct);
            note = "XML assinado com o certificado do perfil e validado localmente.";
            job.Done = DateTimeOffset.UtcNow;
            job.LastError = null;
        }
        catch (Exception error) when (error is EsocialProfileChanged or MissingRecord or InvalidData or ConcurrentEdit or ExternalUnavailable
            or EsaFormatException or XmlException or CryptographicException)
        {
            note = error switch
            {
                InvalidData or ConcurrentEdit or ExternalUnavailable or EsaFormatException => error.Message,
                EsocialProfileChanged or MissingRecord => "A revisão, a origem, o certificado ou a autorização mudou. Confira o evento e solicite novamente.",
                _ => "Não foi possível assinar o XML. Confira o arquivo e o certificado configurado."
            };
            job.Failed = DateTimeOffset.UtcNow;
            job.LastError = error.GetType().Name;
        }
        job.Payload = JsonSerializer.Serialize(new { note });
    }

    private async Task SignRevisionAsync(TonniDb db, QueuedJob job, CancellationToken ct)
    {
        if (eventXml is null || protection is null) throw new ExternalUnavailable("A assinatura de eventos precisa ser configurada no worker de SST.");
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct)) throw new EsocialProfileChanged();
        var (input, actor, record, profile, check) = await ResolveDispatchAsync(db, job, ct);
        if (record is null || record.Version != input.EventVersion) throw new EsocialProfileChanged();
        var revision = await TrackedRevisionAsync(db, job, input.Revision, ct) ?? throw new EsocialProfileChanged();
        if (revision.EventId != record.Id || revision.Number != record.CurrentRevision || revision.SendJobId.HasValue
            || !await LinkedAsync(db, job, revision, ct)) throw new EsocialProfileChanged();
        var account = await db.Accounts.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == input.RequestedBy && row.Active, ct) ?? throw new EsocialProfileChanged();
        var access = DispatchAccess(job, actor, account);
        var source = await ReadDispatchSourceAsync(db, access, record, revision, ct);
        var cpf = SstEsocialEvents.Unprotect(protection, revision, revision.WorkerDocument);
        var xml = SstEsocialEvents.Unprotect(protection, revision, input.Input);
        var xmlId = eventXml.ValidateUnsigned(xml, record, source, cpf, revision.PreviousReceipt, profile);
        await SstEsocialEvents.EnsureUniqueXmlAsync(db, revision, xmlId, ct);
        using var certificate = OpenChecked(profile, check);
        var signed = SstEsocialEventXml.Sign(xml, certificate);
        var validated = eventXml.Validate(signed, record, source, cpf, revision.PreviousReceipt, profile);
        await SstEsocialEvents.EnsureSeparateEndingAsync(db, record, validated.Packet, ct);
        Esocial.ReadBatch(Esocial.CreateBatch(profile, validated.Id, validated.Packet), profile, schemaPath!);
        SstEsocialEvents.StoreValidated(protection, record, revision, validated.Id, signed, account.Id, account.Name);
        new AccessService(db, access).Log(record.Id, "sst.esocial_assinatura_validar");
    }

    private static async Task<DispatchContext> ResolveDispatchAsync(TonniDb db, QueuedJob job, CancellationToken ct)
    {
        var input = JsonSerializer.Deserialize<EsocialDispatch>(job.Payload, JsonSerializerOptions.Web);
        if (input?.Binding is null || input.RequestedBy == Guid.Empty) throw new EsocialProfileChanged();
        var order = input.Order.HasValue ? await SstEsocialProfiles.Scope(db.Orders.IgnoreQueryFilters().AsNoTracking(), job.CompanyId, job.BranchId)
            .SingleOrDefaultAsync(row => row.Id == input.Order && !row.Archived, ct) ?? throw new EsocialProfileChanged() : null;
        var actor = await MembershipAsync(db, job, input.RequestedBy, ct);
        if (actor is null || !actor.Permissions.Contains(Permission.Operations) || !actor.Permissions.Contains(Permission.Clinical)
            || actor.Role != Roles.Administrator && order is not null && order.AssignedId != input.RequestedBy)
            throw new EsocialProfileChanged();
        DbScope.Actor(db, input.RequestedBy, false, "");
        if ((await SstClinicalAccess.RestrictedBranchesAsync(db, input.RequestedBy, ct)).Contains(job.BranchId))
            throw new EsocialProfileChanged();
        var record = input.Event.HasValue ? await SstEsocialProfiles.Scope(db.SstEsocialEvents.IgnoreQueryFilters(), job.CompanyId, job.BranchId)
            .SingleOrDefaultAsync(row => row.Id == input.Event && row.OrderId == input.Order, ct) ?? throw new EsocialProfileChanged() : null;
        var employerId = record?.EmployerId ?? order?.ClientUnitId ?? throw new EsocialProfileChanged();
        if (order is not null && order.ClientUnitId != employerId || record is not null && (record.Environment != IntegrationCatalog.Testing
            || actor.Role != Roles.Administrator && record.CreatorId != input.RequestedBy
            || record.Kind == SstEsocialSources.Exposure && !actor.Permissions.Contains(Permission.Reports))) throw new EsocialProfileChanged();
        var (profile, employer, check) = await SstEsocialProfiles.ForEmployerAsync(db, job.CompanyId, job.BranchId, employerId, ct);
        var binding = input.Binding;
        var now = DateTimeOffset.UtcNow;
        if (!SstEsocialProfiles.IsReady(profile, employer, check, now) || profile?.Id != binding.Profile || profile.Version != binding.Version
            || check?.Id != binding.Check)
            throw new EsocialProfileChanged();
        return new(input, actor, record, profile, check);
    }

    private X509Certificate2 OpenChecked(SstEsocialProfile profile, SstEsocialCheck check)
    {
        var certificate = Open(profile, DateTimeOffset.UtcNow, out var outcome);
        if (certificate is not null && outcome.Fingerprint == check.Fingerprint) return certificate;
        certificate?.Dispose();
        throw new EsocialProfileChanged();
    }

    private async Task<EsocialSource> ReadDispatchSourceAsync(TonniDb db, Access access, SstEsocialEvent record,
        SstEsocialEventRevision revision, CancellationToken ct)
    {
        DbScope.Context(db, access.CompanyId, [access.BranchId], access.BranchId);
        var source = await SstEsocialEvents.ReadSourceForDispatchAsync(db, access, protection!, record, ct);
        if (source.Employer != record.EmployerId || !source.SameTransmissionSource(SstEsocialEvents.Snapshot(protection!, revision)))
            throw new EsocialProfileChanged();
        return source;
    }

    private static Access DispatchAccess(QueuedJob job, Membership actor, Account account) => new()
    {
        Account = account,
        Current = new AllowedUnit(job.CompanyId, "", job.BranchId, "", actor.Role, actor.Permissions, false)
    };

    private static Task<bool> LinkedAsync(TonniDb db, QueuedJob job, SstEsocialEventRevision revision, CancellationToken ct) =>
        SstEsocialProfiles.Scope(db.SstEsocialEventJobs.IgnoreQueryFilters().AsNoTracking(), job.CompanyId, job.BranchId)
            .AnyAsync(row => row.Id == job.Id && row.RevisionId == revision.Id, ct);

    public static async Task RecordSendFailureAsync(TonniDb db, QueuedJob job, bool stopped, CancellationToken ct)
    {
        using var data = JsonDocument.Parse(job.Payload);
        if (!data.RootElement.TryGetProperty("revision", out var property) || !property.TryGetGuid(out var id)) return;
        var revision = await TrackedRevisionAsync(db, job, id, ct);
        if (revision?.SendJobId != job.Id || revision.Status != SstEsocialEvents.Queued) return;
        revision.Status = stopped ? SstEsocialEvents.Stopped : SstEsocialEvents.Uncertain;
        revision.Updated = DateTimeOffset.UtcNow;
    }

    private static Task<SstEsocialEventRevision?> TrackedRevisionAsync(TonniDb db, QueuedJob job, Guid? id, CancellationToken ct) =>
        SstEsocialProfiles.Scope(db.SstEsocialEventRevisions.IgnoreQueryFilters(), job.CompanyId, job.BranchId).SingleOrDefaultAsync(row => row.Id == id, ct);

    private static void ApplyResult(QueuedJob job, SstEsocialEventRevision revision, EsocialResult result)
    {
        var sending = job.Kind == "esocial.envio";
        var protocol = result.Protocol;
        var validProtocol = protocol is { Length: >= 4 and <= 50 } && protocol.All(ch => char.IsAsciiDigit(ch) || ch == '.');
        if (sending)
        {
            revision.Status = result.Code switch
            {
                "201" or "202" or "203" when validProtocol => SstEsocialEvents.Pending,
                "401" or "402" or "403" or "404" or "405" or "406" or "407" => SstEsocialEvents.Rejected,
                _ => SstEsocialEvents.Uncertain
            };
            if (revision.Status == SstEsocialEvents.Pending) revision.Protocol = protocol!;
        }
        else if (validProtocol && protocol == revision.Protocol && result.Event is { } evt && evt.Id == revision.XmlId)
        {
            var receipt = evt.Receipt;
            if (evt.Code is "201" or "202")
            {
                if (receipt is { Length: >= 4 and <= 50 } && receipt.All(ch => char.IsAsciiDigit(ch) || ch == '.'))
                {
                    revision.Status = SstEsocialEvents.Accepted;
                    revision.Receipt = receipt;
                }
            }
            else if (evt.Code.Length == 3 && evt.Code[0] == '4' && evt.Code.All(char.IsAsciiDigit) && string.IsNullOrEmpty(receipt))
                revision.Status = SstEsocialEvents.Rejected;
        }
        revision.Updated = DateTimeOffset.UtcNow;
    }

    private static async Task<Membership?> MembershipAsync(TonniDb db, QueuedJob job, Guid actor, CancellationToken ct)
    {
        return await (from member in SstEsocialProfiles.Scope(db.Memberships.IgnoreQueryFilters().AsNoTracking(), job.CompanyId, job.BranchId)
                      join account in db.Accounts.IgnoreQueryFilters().AsNoTracking() on member.AccountId equals account.Id
                      join branch in db.Branches.IgnoreQueryFilters().AsNoTracking()
                          on new { member.CompanyId, Id = member.BranchId } equals new { branch.CompanyId, branch.Id }
                      where account.Id == actor && member.Active && account.Active && branch.Active
                      select member).SingleOrDefaultAsync(ct);
    }

    private static EsocialCertificateOutcome Missing(string message) => new(IntegrationCatalog.Missing, message);
}

public sealed class EsocialProfileChanged : Exception;
