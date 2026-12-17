using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateCommercialModel
{
    internal static void Configure(ModelBuilder model)
    {
        var day = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var opportunity = model.Entity<ClimateOpportunity>().ToTable("oportunidade_clima");
        opportunity.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id });
        opportunity.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        opportunity.Property(row => row.Id).ValueGeneratedNever();
        opportunity.Property(row => row.Version).IsConcurrencyToken();
        opportunity.Property(row => row.Client).HasMaxLength(150);
        opportunity.Property(row => row.Title).HasMaxLength(120);
        opportunity.Property(row => row.Demand).HasMaxLength(1800);
        opportunity.Property(row => row.Contact).HasMaxLength(150);
        opportunity.Property(row => row.Origin).HasMaxLength(80);
        opportunity.Property(row => row.Urgency).HasMaxLength(20);
        opportunity.Property(row => row.LossReason).HasMaxLength(400);
        opportunity.Property(row => row.Estimate).HasPrecision(14, 2);
        opportunity.Property(row => row.FollowUp).HasConversion(day).HasColumnType("date");
        opportunity.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        opportunity.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SourceOrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        opportunity.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var quote = model.Entity<ClimateQuote>().ToTable("orcamento_clima");
        quote.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.ConversionOperation }).IsUnique();
        quote.Property(row => row.Id).ValueGeneratedNever();
        quote.Property(row => row.Version).IsConcurrencyToken();
        quote.Property(row => row.Client).HasMaxLength(150);
        quote.Property(row => row.Site).HasMaxLength(160);
        quote.Property(row => row.Equipment).HasMaxLength(270);
        quote.Property(row => row.Title).HasMaxLength(120);
        quote.Property(row => row.Description).HasMaxLength(1600);
        quote.Property(row => row.Payment).HasMaxLength(20);
        quote.Property(row => row.Terms).HasMaxLength(1000);
        quote.Property(row => row.PaymentTerms).HasMaxLength(300);
        quote.Property(row => row.CustomerNotes).HasMaxLength(1000);
        quote.Property(row => row.InternalNotes).HasMaxLength(1000);
        quote.Property(row => row.Warranty).HasMaxLength(300);
        quote.Property(row => row.Items).HasColumnType("json");
        quote.Property(row => row.PresentationSnapshot).HasColumnType("json");
        quote.Property(row => row.Discount).HasPrecision(14, 2);
        quote.Property(row => row.Surcharge).HasPrecision(14, 2);
        quote.Property(row => row.Total).HasPrecision(14, 2);
        quote.Property(row => row.ValidUntil).HasConversion(day).HasColumnType("date");
        quote.Property(row => row.ExecutionDay).HasConversion(day).HasColumnType("date");
        quote.Property(row => row.ExecutionTime).HasConversion(time => time.HasValue ? time.Value.ToTimeSpan() : (TimeSpan?)null,
            value => value.HasValue ? TimeOnly.FromTimeSpan(value.Value) : null).HasColumnType("time");
        quote.Property(row => row.Destination).HasMaxLength(32);
        quote.Property(row => row.Status).HasMaxLength(20);
        quote.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<ClimateOpportunity>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.OpportunityId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<ClimatePlace>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlaceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_orcamento_local_escopo");
        quote.HasOne<ClimateEquipment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<WorkOrder>().WithOne().HasForeignKey<ClimateQuote>(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey<WorkOrder>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<ClimateContract>().WithOne().HasForeignKey<ClimateQuote>(row => new { row.CompanyId, row.BranchId, Id = row.ContractId })
            .HasPrincipalKey<ClimateContract>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);

        var history = model.Entity<ClimateQuoteEvent>().ToTable("orcamento_clima_evento");
        history.HasIndex(row => new { row.CompanyId, row.BranchId, row.QuoteId, row.Version }).IsUnique();
        history.Property(row => row.Status).HasMaxLength(20);
        history.Property(row => row.Note).HasMaxLength(400);
        history.Property(row => row.Author).HasMaxLength(150);
        history.HasOne<ClimateQuote>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.QuoteId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
