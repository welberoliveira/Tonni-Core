using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarProposalSeller(Guid Id, string Name, string? JobTitle);
public sealed record SolarProposalSellerOptions(Guid? Suggested, IReadOnlyList<SolarEngineeringOption> People);

public sealed partial class SolarEngineering
{
    private sealed class ProposalSellerRow
    {
        public Guid Account { get; init; }
        public Guid Membership { get; init; }
        public required string Name { get; init; }
        public required string[] Permissions { get; init; }
        public Guid? ProfileOrigin { get; init; }
        public string? Profile { get; init; }
    }

    private IQueryable<ProposalSellerRow> ProposalSellerRows() =>
        from membership in Within(db.Memberships).AsNoTracking()
        join account in db.Accounts.AsNoTracking() on membership.AccountId equals account.Id
        where membership.Active && account.Active && (Manage || membership.AccountId == Actor)
        select new ProposalSellerRow
        {
            Account = account.Id, Membership = membership.Id, Name = membership.SolarTeamName ?? account.Name,
            Permissions = membership.Permissions, ProfileOrigin = membership.SolarTeamOrigin, Profile = membership.SolarTeamProfile
        };

    public async Task<SolarProposalSellerOptions> ProposalSellerOptionsAsync(Guid order, CancellationToken ct)
    {
        RequireComparison();
        if (!await VisibleOrders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var people = await ProposalSellerRows().OrderBy(row => row.Name).ThenBy(row => row.Account)
            .Select(row => new { row.Account, row.Name, row.Permissions }).ToArrayAsync(ct);
        var options = people.Where(row => row.Permissions.Contains(Permission.Operations))
            .Select(row => new SolarEngineeringOption(row.Account, row.Name)).ToArray();
        var suggested = await SuggestedProposalSellerAsync(order, ct);
        return new(options.Any(row => row.Id == suggested) ? suggested : null, options);
    }

    private Task<Guid?> SuggestedProposalSellerAsync(Guid order, CancellationToken ct) =>
        (from intake in Within(db.SolarOrderIntakes).AsNoTracking()
         join opportunity in Within(db.SolarOpportunities).AsNoTracking() on intake.OpportunityId equals opportunity.Id
         where intake.OrderId == order
         select (Guid?)opportunity.ResponsibleId).SingleOrDefaultAsync(ct);

    private async Task<SolarProposalSeller?> ProposalSellerAsync(SolarProposalInput input, SolarProposalSnapshot? prior, CancellationToken ct)
    {
        if (input.Seller == Guid.Empty) return null;
        if (input.Seller is null && prior is not null) return prior.Seller;
        var chosen = input.Seller ?? await SuggestedProposalSellerAsync(input.Order, ct);
        if (!chosen.HasValue) return null;
        var person = await ProposalSellerRows().SingleOrDefaultAsync(row => row.Account == chosen.Value, ct);
        if (person is not null && person.Permissions.Contains(Permission.Operations))
        {
            var title = TeamAdministration.ReadSolarProfile(protection, Company, person.ProfileOrigin ?? person.Membership, person.Profile).JobTitle;
            return new(person.Account, person.Name, title);
        }
        if (prior?.Seller is { } saved && saved.Id == chosen.Value) return saved;
        if (input.Seller is null) return null;
        throw new InvalidData("Selecione um responsável comercial ativo e autorizado na filial.");
    }

    public const string SellerNameField = "vendedor.nome";
    public const string SellerTitleField = "vendedor.cargo";
    public static IReadOnlyList<string> ProposalModelFields { get; } =
        [.. DocumentTemplates.Fields, SellerNameField, SellerTitleField];

    internal static void AddProposalSellerFields(IDictionary<string, string> fields, SolarProposalSeller? seller)
    {
        fields[SellerNameField] = seller?.Name ?? "";
        fields[SellerTitleField] = seller?.JobTitle ?? "";
    }
}
