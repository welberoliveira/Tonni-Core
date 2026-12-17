using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed record ClimateDeadlineSourceRow
{
    public Guid Id { get; init; }
    public string Category { get; init; } = "";
    public string Title { get; init; } = "";
    public string Client { get; init; } = "";
    public ushort? Number { get; init; }
    public DateOnly Due { get; init; }
}

public sealed partial class ClimateSitePmocs
{
    internal IQueryable<ClimateDeadlineSourceRow> DeadlinePlans()
    {
        Require();
        return Directory().Where(row => !row.Archived && row.LatestEdition.HasValue && row.Revoked == null && row.ValidUntil.HasValue)
            .Select(row => new ClimateDeadlineSourceRow
            {
                Id = row.Id, Category = ClimateDeadlines.Pmoc, Title = row.Place, Client = row.Client, Number = row.Number, Due = row.ValidUntil!.Value
            });
    }
}

public sealed partial class ClimatePlans
{
    internal IQueryable<ClimateDeadlineSourceRow> DeadlineContracts()
    {
        Require(true);
        return Contracts().Where(row => row.Active).Select(row => new ClimateDeadlineSourceRow
        {
            Id = row.Id, Category = ClimateDeadlines.Contract, Title = row.Name, Client = row.Client, Number = null, Due = row.EndsOn
        });
    }

    private IQueryable<ClimateRoutineView> UpcomingRoutines() =>
        Routines().Where(row => row.Active && (!row.UsageIntervalHours.HasValue || row.MeterDue)
            && (!row.ContractId.HasValue || row.ContractEndsOn >= row.NextDay));

    internal IQueryable<ClimateDeadlineSourceRow> DeadlineRoutines()
    {
        Require();
        return UpcomingRoutines().Select(row => new ClimateDeadlineSourceRow
        {
            Id = row.Id, Category = ClimateDeadlines.Routine, Title = row.Name + " · " + row.Equipment, Client = row.Client,
            Number = null, Due = row.NextDay
        });
    }
}

public sealed partial class ClimateAftercare
{
    internal IQueryable<ClimateDeadlineSourceRow> DeadlineWarranties()
    {
        Require();
        return Warranties().Where(row => row.Record.Issued.HasValue && row.Record.Archived == null)
            .Select(row => new ClimateDeadlineSourceRow
            {
                Id = row.Record.Id, Category = ClimateDeadlines.Warranty, Title = row.Record.Service, Client = row.Client,
                Number = row.Record.SequenceNumber, Due = row.Record.EndsOn
            });
    }
}

public sealed partial class ClimateCommercial
{
    internal IQueryable<ClimateDeadlineSourceRow> DeadlineQuotes()
    {
        RequireQuotes();
        return Quotes.AsNoTracking().Where(row => row.Status == Draft || row.Status == Presented || row.Status == Approved)
            .Select(row => new ClimateDeadlineSourceRow
            {
                Id = row.Id, Category = ClimateDeadlines.Quote, Title = row.Title, Client = row.Client, Number = row.Number, Due = row.ValidUntil
            });
    }
}
