using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstExposureDispatchInput(string? Action, Guid[]? Events);
public sealed record SstMedicalDispatchInput(string? Action, Guid[]? Events, EsocialEventFilter? Filter = null);
public sealed record SstEsocialDispatchRow(Guid EventId, string Code, string Reference, string Environment, int Revision,
    string Status, string Protocol, string? Error);
public sealed record SstEsocialDispatchPreview(IReadOnlyList<SstEsocialDispatchRow> Rows, string? Token);
public sealed record SstEsocialDispatchJob(Guid EventId, Guid JobId);
public sealed record SstEsocialDispatchResult(string Action, IReadOnlyList<SstEsocialDispatchJob> Jobs);

public sealed partial class SstEsocialEvents
{
    public const string ExposureDispatchPath = "/eventos-esocial/acoes-em-massa";
    public const string SendExposure = "enviar";
    public const string QueryExposure = "consultar";
    public const int ExposureDispatchLimit = 25;
    public const int MedicalDispatchLimit = 100;

    private sealed record DispatchTarget(SstEsocialEvent Record, SstEsocialEventRevision Revision);
    private sealed record DispatchSelectionItem(Guid EventId, Guid RevisionId, int Version, Guid Operation,
        Guid ProfileId, int ProfileVersion, Guid CertificateCheck, string Protocol);
    private sealed record DispatchToken(Guid Id, Guid Actor, Guid Company, Guid Branch, string Action, DispatchSelectionItem[] Selection);

    public Task<SstEsocialDispatchPreview> PreviewExposureDispatchAsync(SstExposureDispatchInput input, CancellationToken ct) =>
        PreviewDispatchAsync(SstEsocialSources.Exposure, input.Action, input.Events, null, ct);

    public Task<SstEsocialDispatchPreview> PreviewMedicalDispatchAsync(SstMedicalDispatchInput input, CancellationToken ct) =>
        PreviewDispatchAsync(SstEsocialSources.Medical, input.Action, input.Events, input.Filter, ct);

    private async Task<SstEsocialDispatchPreview> PreviewDispatchAsync(string kind, string? action, Guid[]? events,
        EsocialEventFilter? filter, CancellationToken ct)
    {
        RequireBatchDispatch();
        var send = IsBatchSend(action);
        var limit = kind == SstEsocialSources.Medical ? MedicalDispatchLimit : ExposureDispatchLimit;
        if (filter is not null && events is { Length: > 0 })
            throw new InvalidData("Escolha entre os eventos marcados e todos os elegíveis do recorte.");
        var ids = filter is null ? (events ?? []).Distinct().ToArray() : await MedicalDispatchIdsAsync(filter, send, ct);
        if (ids.Length == 0 && filter is not null)
            throw new InvalidData("Nenhum evento S-2220 elegível neste recorte de produção restrita.");
        if (ids.Length is 0 || ids.Length > limit || ids.Contains(Guid.Empty))
            throw new InvalidData($"Selecione de 1 a {limit} eventos {kind} por lote.");
        var targets = await LoadDispatchTargetsAsync(kind, ids, tracking: false, ct);
        var rows = new List<SstEsocialDispatchRow>(targets.Length);
        var approved = new List<DispatchSelectionItem>(targets.Length);
        foreach (var target in targets)
        {
            string? error = null;
            try
            {
                var ready = await VerifyDispatchTargetAsync(target, send, ct);
                approved.Add(DispatchSelection(target, Guid.NewGuid(), ready));
            }
            catch (Exception failure) when (failure is InvalidData or ConcurrentEdit or ExternalUnavailable)
            {
                error = failure.Message;
            }
            var record = target.Record;
            var revision = target.Revision;
            rows.Add(new(record.Id, RecordCode.Format(record.SequenceNumber, Prefix), record.Reference, record.Environment,
                revision.Number, revision.Status, revision.Protocol, error));
        }
        var plan = new DispatchToken(Guid.NewGuid(), access.User.Id, Company, Branch, action!, approved.ToArray());
        var token = approved.Count == targets.Length ? DispatchProtector(kind).Protect(JsonSerializer.Serialize(plan), TimeSpan.FromMinutes(15)) : null;
        audit.Log(Branch, BatchAudit(kind, "prever"), detail: $"{action} · {approved.Count}/{targets.Length}");
        await db.SaveChangesAsync(ct);
        return new(rows, token);
    }

    public Task<SstEsocialDispatchResult> ConfirmExposureDispatchAsync(string? preview, CancellationToken ct) =>
        ConfirmDispatchAsync(SstEsocialSources.Exposure, preview, ct);

    public Task<SstEsocialDispatchResult> ConfirmMedicalDispatchAsync(string? preview, CancellationToken ct) =>
        ConfirmDispatchAsync(SstEsocialSources.Medical, preview, ct);

    private async Task<SstEsocialDispatchResult> ConfirmDispatchAsync(string kind, string? preview, CancellationToken ct)
    {
        RequireBatchDispatch();
        var plan = OpenDispatch(kind, preview);
        if (plan.Actor != access.User.Id || plan.Company != Company || plan.Branch != Branch) throw new MissingRecord();
        var send = IsBatchSend(plan.Action);
        await using var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var ids = plan.Selection.Select(item => item.EventId).ToArray();
        var targets = (await LoadDispatchTargetsAsync(kind, ids, tracking: true, ct)).ToDictionary(row => row.Record.Id);
        var jobs = plan.Selection.Select(item => new SstEsocialDispatchJob(item.EventId, item.Operation)).ToArray();
        var confirmed = BatchAudit(kind, "confirmar");
        if (await Local(db.Audit).AnyAsync(row => row.ActorId == plan.Actor && row.EntityId == plan.Id && row.Action == confirmed, ct))
            return new(plan.Action, jobs);

        var prepared = new List<(DispatchTarget Target, DispatchSelectionItem Selection, DispatchReady Ready)>(ids.Length);
        foreach (var item in plan.Selection)
        {
            var target = targets[item.EventId];
            var code = RecordCode.Format(target.Record.SequenceNumber, Prefix);
            if (target.Record.Version != item.Version || target.Revision.Id != item.RevisionId || target.Revision.Protocol != item.Protocol)
                throw new ConcurrentEdit($"A revisão ou o protocolo do evento {code} mudou. Gere uma nova prévia.");
            DispatchReady ready;
            try { ready = await VerifyDispatchTargetAsync(target, send, ct); }
            catch (Exception error) when (error is InvalidData or ConcurrentEdit)
            { throw new ConcurrentEdit($"Confira o evento {code} e gere outra prévia. {error.Message}"); }
            if (DispatchSelection(target, item.Operation, ready) != item)
                throw new ConcurrentEdit($"A conferência do certificado do evento {code} mudou. Gere uma nova prévia.");
            prepared.Add((target, item, ready));
        }
        foreach (var item in prepared)
            EnqueueDispatch(item.Target.Record, item.Target.Revision, item.Selection.Operation, item.Ready, send);
        audit.Log(plan.Id, confirmed, detail: $"{plan.Action} · {jobs.Length} evento(s)");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return new(plan.Action, jobs);
    }

    private void RequireBatchDispatch()
    {
        Require();
        access.Require(Permission.Reports);
    }

    private async Task<Guid[]> MedicalDispatchIdsAsync(EsocialEventFilter filter, bool send, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(filter.Environment) && filter.Environment != IntegrationCatalog.Testing)
            throw new InvalidData("Esta ação usa eventos do ambiente de produção restrita.");
        var testing = filter with { Kind = SstEsocialSources.Medical, Environment = IntegrationCatalog.Testing };
        var candidates = FilterEvents(testing, false).Where(row => send ? row.Status == Validated : row.Status == Pending && row.Protocol != "");
        var rows = await ReadSpecializedAsync(candidates, testing, 0, MedicalDispatchLimit + 1, ct);
        if (rows.Length > MedicalDispatchLimit)
            throw new InvalidData($"Refine os filtros para conferir até {MedicalDispatchLimit} eventos S-2220 por lote.");
        return rows.Select(row => row.Id).ToArray();
    }

    private async Task<DispatchTarget[]> LoadDispatchTargetsAsync(string kind, Guid[] ids, bool tracking, CancellationToken ct)
    {
        var query = from row in Events
                    join revision in Revisions on new { row.Id, Number = row.CurrentRevision } equals new { Id = revision.EventId, revision.Number }
                    where row.Kind == kind && ids.Contains(row.Id)
                    orderby row.SequenceNumber, row.Id
                    select new DispatchTarget(row, revision);
        var result = await (tracking ? query : query.AsNoTracking()).ToArrayAsync(ct);
        return result.Length == ids.Length ? result : throw new MissingRecord();
    }

    private Task<DispatchReady> VerifyDispatchTargetAsync(DispatchTarget target, bool send, CancellationToken ct)
    {
        if (target.Record.Environment != IntegrationCatalog.Testing)
            throw new InvalidData("Esta ação usa eventos do ambiente de produção restrita.");
        return PrepareDispatchAsync(target.Record, target.Revision, send, ct);
    }

    private static DispatchSelectionItem DispatchSelection(DispatchTarget target, Guid operation, DispatchReady ready) =>
        new(target.Record.Id, target.Revision.Id, target.Record.Version, operation, ready.Profile.Id,
            ready.Profile.Version, ready.Check.Id, target.Revision.Protocol);

    private static bool IsBatchSend(string? action) => action switch
    {
        SendExposure => true,
        QueryExposure => false,
        _ => throw new InvalidData("Selecione uma ação em massa do eSocial.")
    };

    private static string BatchAudit(string kind, string action) =>
        $"sst.esocial_{(kind == SstEsocialSources.Medical ? "s2220" : "s2240")}_lote_{action}";

    private ITimeLimitedDataProtector DispatchProtector(string kind) => protection.CreateProtector(
        kind == SstEsocialSources.Medical ? "Tonni.Sst.S2220.Lote.v1" : "Tonni.Sst.S2240.Lote.v1").ToTimeLimitedDataProtector();

    private DispatchToken OpenDispatch(string kind, string? preview)
    {
        const string invalid = "A prévia do lote expirou ou é inválida. Verifique os eventos novamente.";
        var maximum = kind == SstEsocialSources.Medical ? 100000 : 30000;
        if (string.IsNullOrWhiteSpace(preview) || preview.Length > maximum) throw new InvalidData(invalid);
        try { return JsonSerializer.Deserialize<DispatchToken>(DispatchProtector(kind).Unprotect(preview)) ?? throw new InvalidData(invalid); }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException) { throw new InvalidData(invalid); }
    }
}
