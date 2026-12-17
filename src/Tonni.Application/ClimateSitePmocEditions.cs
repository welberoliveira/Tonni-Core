using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateSitePmocs
{
    private const string DocumentTitle = "Plano de Manutenção, Operação e Controle";
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<ClimateSitePmocPreview> PreviewAsync(Guid id, CancellationToken ct)
    {
        Require(true);
        var record = await Records.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var prepared = await PrepareAsync(record, ct);
        var lines = prepared.Brand?.Identification is { Count: > 0 } identification
            ? [.. identification, "", .. prepared.Lines] : prepared.Lines;
        return new(record.Version, prepared.Digest, lines, prepared.Pending);
    }

    public async Task<Guid> IssueAsync(Guid id, ClimateSitePmocConfirmation input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.Operation == Guid.Empty || input.Digest is not { Length: 64 })
            throw new InvalidData("Gere uma prévia atualizada antes de emitir o PMOC.");
        var existing = await Editions.AsNoTracking().Where(row => row.Id == input.Operation)
            .Select(row => new { row.PmocId, row.DraftVersion, row.Digest }).SingleOrDefaultAsync(ct);
        if (existing is not null)
        {
            if (existing.PmocId == id && existing.DraftVersion == input.Version && existing.Digest == input.Digest) return input.Operation;
            throw new ConcurrentEdit("Este envio de emissão já foi utilizado.");
        }
        var plan = await Records.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (plan.Version != input.Version) throw new ConcurrentEdit("O rascunho mudou. Confira a nova prévia.");
        var prepared = await PrepareAsync(plan, ct);
        if (prepared.Digest is null) throw new InvalidData(string.Join(" ", prepared.Pending));
        if (prepared.Digest != input.Digest) throw new ConcurrentEdit("Os dados do plano ou o cabeçalho dos documentos mudaram. Confira a nova prévia.");
        var latest = await Editions.AsNoTracking().Where(row => row.PmocId == id).OrderByDescending(row => row.Revision)
            .Select(row => new { row.Revision, row.Digest, row.Revoked }).FirstOrDefaultAsync(ct);
        if (latest is not null && latest.Revoked is null && latest.Digest == prepared.Digest)
            throw new InvalidData("A última emissão já contém estes dados. Consulte o PDF no histórico.");

        var revision = (latest?.Revision ?? 0) + 1;
        var code = RecordCode.Format(plan.Number, Prefix);
        var now = DateTimeOffset.UtcNow;
        var pdf = PdfReport.Create($"{DocumentTitle} · {code}", new[]
        {
            $"Emissão {revision} · {ClimateAgenda.LocalDay(now):dd/MM/yyyy} {ClimateAgenda.LocalTime(now):HH:mm}",
            $"Emitido no Tonni por {access.User.Name}", ""
        }.Concat(prepared.Lines), footerLine: $"{code} · Emissão {revision}", brand: prepared.Brand);
        if (pdf.Length > 8 * 1024 * 1024) throw new InvalidData("O PDF excede o limite de 8 MB.");
        var data = Decode(plan);
        db.ClimateSitePmocEditions.Add(new()
        {
            Id = input.Operation, CompanyId = Company, BranchId = Branch, PmocId = plan.Id, Revision = revision, DraftVersion = plan.Version,
            Digest = prepared.Digest, Snapshot = prepared.Snapshot!, Pdf = pdf, StartsOn = data.StartsOn, ValidUntil = data.ValidUntil,
            AuthorId = access.User.Id, Author = access.User.Name, Issued = now
        });
        plan.Version++;
        plan.Changed = now;
        await LogAsync(input.Operation, "clima.pmoc_local_emitir", ct);
        return input.Operation;
    }

    public async Task<(byte[] Content, string Name)> DownloadAsync(Guid id, Guid edition, CancellationToken ct)
    {
        Require();
        var file = await (from issue in Editions.AsNoTracking()
                          join plan in Records.AsNoTracking() on issue.PmocId equals plan.Id
                          where plan.Id == id && issue.Id == edition
                          select new { issue.Pdf, issue.Revision, plan.Number }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await LogAsync(edition, "clima.pmoc_local_exportar", ct);
        return (file.Pdf, FileName(file.Number, file.Revision));
    }

    public async Task RevokeAsync(Guid id, Guid edition, ClimateSitePmocRevocation input, CancellationToken ct)
    {
        await LockAsync(ct);
        var reason = CompanyService.Text(input.Reason, "Motivo da revogação", 400);
        var plan = await Records.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (plan.Version != input.Version) throw new ConcurrentEdit();
        var issue = await Editions.SingleOrDefaultAsync(row => row.PmocId == id && row.Id == edition, ct) ?? throw new MissingRecord();
        if (issue.Revoked.HasValue) return;
        issue.Revoked = DateTimeOffset.UtcNow;
        issue.RevocationReason = reason;
        plan.Version++;
        plan.Changed = issue.Revoked.Value;
        await RevokePortalLinksAsync(Editions.Where(row => row.Id == edition), issue.Revoked.Value, ct);
        await LogAsync(edition, "clima.pmoc_local_revogar", ct);
    }

    private async Task RevokePortalLinksAsync(IQueryable<ClimateSitePmocEdition> editions, DateTimeOffset instant, CancellationToken ct)
    {
        var ids = editions.Select(edition => edition.Id);
        var links = Local(db.ClimatePortalLinks).Where(row => row.SitePmocEditionId.HasValue
            && ids.Contains(row.SitePmocEditionId.Value) && row.RevokedAt == null);
        var changed = await links.Select(row => row.Id).ToArrayAsync(ct);
        if (changed.Length == 0) return;
        await links.ExecuteUpdateAsync(update => update.SetProperty(row => row.RevokedAt, instant).SetProperty(row => row.Version, row => row.Version + 1), ct);
        foreach (var key in changed) audit.Log(key, "clima.portal_revogar_pmoc");
    }

    internal static string FileName(ushort number, int revision) => $"{RecordCode.Format(number, Prefix)}-R{revision}.pdf";

    private async Task<Prepared> PrepareAsync(ClimateSitePmoc record, CancellationToken ct)
    {
        var data = Decode(record);
        var pending = new List<string>();
        var lines = new List<string>();
        if (record.Archived.HasValue) pending.Add("Restaure o PMOC para emitir.");
        if (data.ValidUntil < ClimatePortal.Today) pending.Add("Atualize a validade do plano.");
        if (string.IsNullOrEmpty(data.TechnicalResponsible)) pending.Add("Informe o responsável técnico.");
        if (string.IsNullOrEmpty(data.ProfessionalRegistration)) pending.Add("Informe o registro profissional.");
        if (string.IsNullOrEmpty(data.TechnicalReference)) pending.Add("Informe a referência do documento de responsabilidade técnica.");
        if (string.IsNullOrEmpty(data.EmergencyPlan)) pending.Add("Descreva como proceder em falhas e emergências.");
        ClimateSitePmocSite site;
        ClimateSitePmocAsset[] equipment;
        try
        {
            site = await FindSiteAsync(record.ClientUnitId, record.PlaceId, ct);
            equipment = await CheckEquipmentAsync(record.PlaceId, data.Equipment!, ct);
        }
        catch (InvalidData error) { return new(null, null, [], [.. pending, error.Message]); }

        var routines = await RoutinesAsync(data.Equipment!, data.StartsOn, data.ValidUntil, ct);
        lines.AddRange([
            $"Prestador: {access.Unit.Company} · Filial: {access.Unit.Branch}",
            $"Cliente: {site.Client}",
            $"Local: {site.Place}",
            $"Endereço: {site.Address}",
            $"Atividade do local: {data.Category}"
        ]);
        if (site.Contact.Length > 0) lines.Add($"Contato do local: {site.Contact}");
        lines.AddRange([
            $"Vigência: {data.StartsOn:dd/MM/yyyy} a {data.ValidUntil:dd/MM/yyyy}", "",
            "Responsáveis", $"{data.PropertyRole}: {data.PropertyResponsible}"
        ]);
        Optional(lines, "Contato do responsável pelo imóvel", data.PropertyContact);
        Optional(lines, "Responsável técnico", data.TechnicalResponsible);
        Optional(lines, "Registro profissional", data.ProfessionalRegistration);
        Optional(lines, "Documento de responsabilidade técnica", data.TechnicalReference);
        lines.AddRange(["", "Ambientes e equipamentos"]);
        foreach (var room in equipment.GroupBy(item => item.RoomId))
        {
            var details = room.First();
            var roomTitle = new List<string> { details.Room, details.Usage };
            if (details.Area.HasValue) roomTitle.Add($"área {details.Area.Value.ToString("N2", Pt)} m²");
            if (details.Occupants.HasValue) roomTitle.Add($"ocupação {details.Occupants.Value} pessoas");
            if (room.Any(item => item.Capacity.HasValue))
                roomTitle.Add($"capacidade instalada informada {room.Sum(item => (long)(item.Capacity ?? 0)).ToString("N0", Pt)} BTU/h");
            lines.AddRange(["", string.Join(" · ", roomTitle)]);
            AddRoomProfile(lines, details.RoomProfile);
            Optional(lines, "Observações do ambiente", details.Notes);
            foreach (var item in room)
            {
                lines.Add($"{item.Code} · {item.Manufacturer} {item.Model} · {item.Kind} · {ClimateAssets.EquipmentSpecification(item.Capacity, item.MinimumTemperature, item.MaximumTemperature)}");
                Optional(lines, "  Código do modelo", item.ModelCode);
                Optional(lines, "  Identificação", item.Serial);
                Optional(lines, "  Fluido refrigerante", item.Refrigerant);
                if (item.Capacity is null && item.MinimumTemperature is null)
                    pending.Add($"Informe a capacidade ou a faixa de temperatura do equipamento {item.Code} antes de emitir.");
                var activities = routines.Where(routine => routine.EquipmentId == item.Id).ToArray();
                if (activities.Length == 0) pending.Add($"Cadastre uma rotina ativa para o equipamento {item.Code} na vigência informada.");
                foreach (var routine in activities) AddRoutine(lines, routine);
            }
        }
        lines.AddRange(["", "Procedimentos em falhas e emergências", data.EmergencyPlan ?? "", ""]);
        Optional(lines, "Observações do plano", data.Notes);
        if (pending.Count != 0) return new(null, null, lines, pending);
        var identity = await ClimateCompanyIdentity.ForDocumentAsync(db, record.CompanyId, ct);
        var snapshot = JsonSerializer.Serialize(new Snapshot(data, site, access.Unit.Company, access.Unit.Branch,
            equipment, routines, identity.Fingerprint), Json);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(snapshot)));
        return new(digest, snapshot, lines, [], identity.Brand);
    }

    private static void AddRoomProfile(List<string> lines, ClimateRoomProfile? profile)
    {
        if (profile is null) return;
        Optional(lines, "Tipo de ambiente", profile.Type);
        Optional(lines, "Entrada de ar exterior", profile.OutsideAir);
        if (profile.FixedOccupants is int fixedCount) lines.Add($"Ocupantes fixos: {fixedCount}");
        if (profile.FloatingOccupants is int floatingCount) lines.Add($"Ocupantes flutuantes: {floatingCount}");
        if (profile.TargetTemperature is decimal target) lines.Add($"Temperatura de referência: {target.ToString("0.##", Pt)} °C");
        if (profile.MinimumTemperature is decimal low && profile.MaximumTemperature is decimal high)
            lines.Add($"Faixa de temperatura: {low.ToString("0.##", Pt)} a {high.ToString("0.##", Pt)} °C");
        if (profile.TargetHumidity is decimal humidity) lines.Add($"Umidade-alvo: {humidity.ToString("0.##", Pt)}%");
    }

    internal async Task<Routine[]> RoutinesAsync(Guid[] equipment, DateOnly starts, DateOnly ends, CancellationToken ct)
    {
        var activeContracts = Local(db.ClimateContracts).AsNoTracking().Where(row => row.Active && row.StartsOn <= ends && row.EndsOn >= starts);
        var planned = await (from routine in Local(db.ClimateRoutines).AsNoTracking()
            join contract in activeContracts on routine.ContractId equals contract.Id into contracts
            from contract in contracts.DefaultIfEmpty()
            where routine.Active && equipment.Contains(routine.EquipmentId) && (routine.ContractId == null || contract != null)
            orderby routine.Name, routine.Id
            select new { routine.Id, routine.EquipmentId, routine.Name, routine.Procedure, routine.ProcedureId, routine.Months,
                routine.CalendarDays, routine.UsageIntervalHours, Contract = contract == null ? null : contract.Name,
                ContractStart = contract == null ? null : (DateOnly?)contract.StartsOn, ContractEnd = contract == null ? null : (DateOnly?)contract.EndsOn })
            .ToArrayAsync(ct);
        var keys = planned.Where(row => row.ProcedureId.HasValue).Select(row => row.ProcedureId!.Value).Distinct().ToArray();
        var revisions = keys.Length == 0 ? [] : await (from procedure in Local(db.ClimateProcedures).AsNoTracking()
            join revision in Local(db.ClimateProcedureRevisions).AsNoTracking() on new { Id = procedure.Id, Revision = procedure.CurrentRevision }
                equals new { Id = revision.ProcedureId, revision.Revision }
            where procedure.Active && keys.Contains(procedure.Id)
            select revision).ToArrayAsync(ct);
        var definitions = revisions.ToDictionary(row => row.ProcedureId, ClimateProcedureSpec.Read);
        return planned.Select(row => new Routine(row.Id, row.EquipmentId, row.Name, row.Procedure,
            row.ProcedureId is Guid id ? definitions.GetValueOrDefault(id) : null, row.Months,
            row.CalendarDays, row.UsageIntervalHours, row.Contract, row.ContractStart, row.ContractEnd)).ToArray();
    }

    internal static string RoutineFrequency(Routine routine) => routine.Hours is int hours ? $"a cada {hours} horas de uso"
        : routine.Days is int days ? $"a cada {days} dias" : $"a cada {routine.Months} {(routine.Months == 1 ? "mês" : "meses")}";

    internal static void AddRoutine(List<string> lines, Routine routine)
    {
        lines.Add($"  Atividade: {routine.Name} · {RoutineFrequency(routine)}");
        if (routine.Contract is not null)
            lines.Add($"  Contrato: {routine.Contract} · {routine.ContractStart:dd/MM/yyyy} a {routine.ContractEnd:dd/MM/yyyy}");
        Optional(lines, "  Instruções", routine.Instructions);
        if (routine.Procedure is not { } procedure) return;
        lines.Add($"  Procedimento: {procedure.Name} · revisão {procedure.Revision}");
        Optional(lines, "  Origem", procedure.Source);
        Optional(lines, "  Orientações do procedimento", procedure.Instructions);
        foreach (var section in procedure.Sections)
        {
            lines.Add($"  {section.Title}");
            lines.AddRange(section.Steps.Select(step => $"  - {step}"));
        }
    }

    private static void Optional(List<string> lines, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) lines.Add($"{label}: {value}");
    }

    private sealed record Prepared(string? Digest, string? Snapshot, IReadOnlyList<string> Lines, IReadOnlyList<string> Pending, ReportBrand? Brand = null);
    private sealed record Snapshot(ClimateSitePmocData Data, ClimateSitePmocSite Site, string Company, string Branch,
        ClimateSitePmocAsset[] Equipment, Routine[] Routines,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BrandFingerprint);
    internal sealed record Routine(Guid Id, Guid EquipmentId, string Name, string Instructions, ClimateProcedureSpec? Procedure,
        int Months, int? Days, int? Hours, string? Contract, DateOnly? ContractStart, DateOnly? ContractEnd);
}
