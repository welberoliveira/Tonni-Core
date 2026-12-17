using System.Data;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record CipaBallotOption(Guid Id, string Name, string Code);
public sealed record CipaVotingAccess(string Title, string Ticket, IReadOnlyList<CipaBallotOption> Candidates);

public sealed class SstCipaBallotBox(TonniDb db, Product product, IDataProtectionProvider protection, TimeProvider clock)
{
    public const string Blank = "branco";
    public const string Void = "nulo";
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public DateTimeOffset LocalNow => TimeZoneInfo.ConvertTime(clock.GetUtcNow(), SaoPaulo);
    public DateOnly Today => DateOnly.FromDateTime(LocalNow.DateTime);
    public static DateOnly VotingDay(SstCipaCycle cycle) => cycle.ElectionDay.AddDays(cycle.Round - 1);
    internal static DateTime Cutoff(SstCipaCycle cycle) => VotingDay(cycle).ToDateTime(TimeOnly.MinValue).AddMinutes(cycle.CloseMinute);
    internal static int Quorum(SstCipaCycle cycle) => cycle.Round switch
    {
        1 => (cycle.Eligible + 1) / 2,
        2 => (cycle.Eligible + 2) / 3,
        _ => 0
    };

    public async Task<CipaVotingAccess> IdentifyAsync(Guid id, string? code, CancellationToken ct)
    {
        var cycle = await FindOpenCycleAsync(id, ct);
        var hash = HashCode(code);
        await ElectorAsync(cycle, hash, ct);
        var candidates = await Candidates(cycle).OrderBy(row => row.Number).Select(row => new { row.Id, row.Number, row.Worker }).ToArrayAsync(ct);
        var ticket = TicketProtector(cycle).Protect(hash, TimeSpan.FromMinutes(15));
        return new(cycle.Title, ticket, candidates.Select(row => new CipaBallotOption(row.Id, row.Worker, RecordCode.Format(row.Number, "CA"))).ToArray());
    }

    public async Task CastAsync(Guid id, string? ticket, string? choice, CancellationToken ct)
    {
        if (ticket is not { Length: >= 20 and <= 750 }) throw InvalidCredential();
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var scope = await FindOpenCycleAsync(id, ct);
        if (!await DbScope.LockActiveBranchAsync(db, scope.CompanyId, scope.BranchId, ct)) throw InvalidCredential();
        var cycle = await FindOpenCycleAsync(id, ct);
        string hash;
        try { hash = TicketProtector(cycle).Unprotect(ticket); }
        catch (CryptographicException) { throw InvalidCredential(); }
        var elector = await ElectorAsync(cycle, hash, ct);
        if (choice is not (Blank or Void))
        {
            if (!Guid.TryParseExact(choice, "D", out var candidate) || !await Candidates(cycle).AnyAsync(row => row.Id == candidate, ct))
                throw new InvalidData("Selecione uma opção da cédula.");
            choice = candidate.ToString("D");
        }
        var ballot = new SstCipaBallot { CompanyId = cycle.CompanyId, BranchId = cycle.BranchId, CycleId = cycle.Id };
        ballot.ProtectedChoice = ChoiceProtector(cycle, ballot.Id).Protect(choice);
        elector.Used = true;
        db.SstCipaBallots.Add(ballot);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    internal async Task<Dictionary<string, int>> TallyAsync(SstCipaCycle cycle, CancellationToken ct)
    {
        if (cycle.Status != SstCipa.Ready) throw new InvalidData("Finalize a votação antes de apurar.");
        var ballots = await Scope(db.SstCipaBallots, cycle).AsNoTracking().Where(row => row.CycleId == cycle.Id)
            .Select(row => new { row.Id, row.ProtectedChoice }).ToArrayAsync(ct);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        try
        {
            foreach (var ballot in ballots)
            {
                var option = ChoiceProtector(cycle, ballot.Id).Unprotect(ballot.ProtectedChoice);
                counts[option] = counts.GetValueOrDefault(option) + 1;
            }
        }
        catch (CryptographicException) { throw new ExternalUnavailable("A urna precisa das chaves originais deste segmento para a apuração."); }
        return counts;
    }

    private IQueryable<SstCipaCandidate> Candidates(SstCipaCycle cycle) => Scope(db.SstCipaCandidates, cycle)
        .AsNoTracking().Where(row => row.CycleId == cycle.Id && !row.Withdrawn);

    private async Task<SstCipaElector> ElectorAsync(SstCipaCycle cycle, string hash, CancellationToken ct) =>
        await Scope(db.SstCipaElectors, cycle).SingleOrDefaultAsync(row => row.CycleId == cycle.Id && row.TokenHash == hash && !row.Used, ct)
        ?? throw InvalidCredential();

    private async Task<SstCipaCycle> FindOpenCycleAsync(Guid id, CancellationToken ct)
    {
        if (product.Slug != "sst") throw new MissingRecord();
        var cycle = await db.SstCipaCycles.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.Active
            && row.Status == SstCipa.Voting && db.Branches.IgnoreQueryFilters().Any(branch => branch.CompanyId == row.CompanyId && branch.Id == row.BranchId && branch.Active)
            && db.SstEstablishments.IgnoreQueryFilters().Any(site => site.CompanyId == row.CompanyId && site.BranchId == row.BranchId
                && site.Id == row.EstablishmentId && site.Active), ct);
        if (cycle is null) throw InvalidCredential();
        var now = LocalNow.DateTime;
        if (now < VotingDay(cycle).ToDateTime(TimeOnly.MinValue).AddMinutes(cycle.OpenMinute) || now >= Cutoff(cycle)) throw InvalidCredential();
        return cycle;
    }

    private static IQueryable<T> Scope<T>(IQueryable<T> rows, SstCipaCycle cycle) where T : class, IBranchRecord => rows.IgnoreQueryFilters()
        .Where(row => row.CompanyId == cycle.CompanyId && row.BranchId == cycle.BranchId);

    private static string HashCode(string? code)
    {
        code = code?.Trim();
        if (code is not { Length: 64 } || !code.All(char.IsAsciiHexDigit)) throw InvalidCredential();
        return IdentitySecurity.Hash(code.ToUpperInvariant());
    }

    private ITimeLimitedDataProtector TicketProtector(SstCipaCycle cycle) => protection.CreateProtector("Tonni.SST.CIPA.Acesso.v1", cycle.Id.ToString("D"),
        cycle.Round.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToTimeLimitedDataProtector();

    private IDataProtector ChoiceProtector(SstCipaCycle cycle, Guid ballot) => protection.CreateProtector("Tonni.SST.CIPA.Urna.v1", cycle.CompanyId.ToString("D"),
        cycle.BranchId.ToString("D"), cycle.Id.ToString("D"), ballot.ToString("D"));

    private static InvalidData InvalidCredential() => new("O código está indisponível ou a votação está fechada.");
}
