using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstNegotiationInput(Guid Operation, int Version, string? Stage, string? Channel, string? Notes, DateOnly? FollowUpOn);
public sealed record SstNegotiationTerms(string Project, string Employer, string Establishment, string Services, string Responsible,
    DateOnly? StartsOn, DateOnly? EndsOn, decimal? MonthlyFee);
public sealed record SstNegotiationEntry(Guid Id, int ProposalVersion, string Stage, string Channel, string Notes, DateOnly? FollowUpOn,
    SstNegotiationTerms? AcceptedTerms, string Author, DateTimeOffset Created);

public sealed partial class SstRelationships
{
    public const string NegotiationPreparing = "Em preparação";
    public const string NegotiationSent = "Enviada";
    public const string NegotiationTalking = "Em negociação";
    public const string NegotiationAccepted = "Aceita";
    public const string NegotiationDeclined = "Recusada";
    public static IReadOnlyList<string> NegotiationStages { get; } =
        [NegotiationPreparing, NegotiationSent, NegotiationTalking, NegotiationAccepted, NegotiationDeclined];
    public static IReadOnlyList<string> NegotiationChannels { get; } = ["E-mail", "Telefone", "Reunião", "Registro interno", "Outro"];
    public bool MayNegotiate => Administrator && Finance;

    public void RequireNegotiation()
    {
        RequireAdmin();
        access.Require(Permission.Finance);
    }

    public static IReadOnlyList<string> NextNegotiationStages(string? stage) => stage switch
    {
        null or NegotiationPreparing => NegotiationStages,
        NegotiationSent or NegotiationTalking => [NegotiationSent, NegotiationTalking, NegotiationAccepted, NegotiationDeclined],
        NegotiationAccepted or NegotiationDeclined => [NegotiationPreparing],
        _ => []
    };

    private IQueryable<SstProjectNegotiation> Negotiations(Guid project) =>
        Local(db.SstProjectNegotiations).Where(item => item.ProjectId == project);

    private async Task<SstNegotiationEntry[]> NegotiationHistoryAsync(Guid project, CancellationToken ct)
    {
        var records = await Negotiations(project).AsNoTracking().OrderByDescending(item => item.ProposalVersion).Take(100).ToArrayAsync(ct);
        return records.Select(item => new SstNegotiationEntry(item.Id, item.ProposalVersion, item.Stage, item.Channel, item.Notes,
            item.FollowUpOn, item.AcceptedTerms is null ? null : JsonSerializer.Deserialize<SstNegotiationTerms>(item.AcceptedTerms),
            item.Author, item.Created)).ToArray();
    }

    public async Task<Guid> RecordNegotiationAsync(Guid project, SstNegotiationInput input, CancellationToken ct)
    {
        RequireNegotiation();
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o registro da negociação antes de salvar.");
        await LockAsync(ct);
        var row = await FindAsync(db.SstProjects, project, ct);
        var items = Negotiations(project);
        if (await items.Where(item => item.OperationId == input.Operation).Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct) is Guid saved)
            return saved;
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Status != Proposal || !NextNegotiationStages(row.NegotiationStage).Contains(input.Stage))
            throw new InvalidData("Essa etapa não está disponível para a proposta.");
        if (!NegotiationChannels.Contains(input.Channel)) throw new InvalidData("Selecione o canal do registro.");
        if (input.FollowUpOn is DateOnly date && (date < SstTrainings.Today || date.Year > 2100
            || input.Stage is NegotiationAccepted or NegotiationDeclined))
            throw new InvalidData("Informe a próxima data de contato somente em uma negociação em andamento.");
        var notes = CompanyService.Text(input.Notes, "Registro da negociação", 800);
        var entry = new SstProjectNegotiation { CompanyId = Company, BranchId = Branch, ProjectId = project,
            OperationId = input.Operation, ProposalVersion = row.Version, Stage = input.Stage!, Channel = input.Channel!,
            Notes = notes, FollowUpOn = input.FollowUpOn, Created = DateTimeOffset.UtcNow, Author = Author() };
        if (input.Stage == NegotiationAccepted)
        {
            var employer = await ValidateEmployerAsync(row.ClientUnitId, row.EstablishmentId, ct);
            if (!row.StartsOn.HasValue || row.EndsOn < SstTrainings.Today)
                throw new InvalidData("Confira o início e o vencimento da vigência antes de registrar o aceite.");
            if (row.ProfessionalId is Guid person) await ResolveAsync(person, employer, row.StartsOn.Value, ct);
            var client = await Projects().Where(item => item.Record.Id == project)
                .Select(item => new { item.Employer, item.Establishment }).SingleAsync(ct);
            entry.AcceptedTerms = JsonSerializer.Serialize(new SstNegotiationTerms(row.Name, client.Employer, client.Establishment,
                row.Services, row.Responsible, row.StartsOn, row.EndsOn, row.MonthlyFee));
        }
        row.NegotiationStage = entry.Stage;
        row.FollowUpOn = entry.FollowUpOn;
        row.Version++;
        db.SstProjectNegotiations.Add(entry);
        await AuditAsync(project, "sst.contrato_negociar", entry.Stage, ct);
        return entry.Id;
    }
}
