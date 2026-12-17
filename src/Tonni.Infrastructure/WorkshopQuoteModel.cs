using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopQuoteModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var quote = model.Entity<WorkshopQuote>().ToTable("orcamento_oficina", table => table.HasCheckConstraint(db.Table("orc_oficina_valido"),
            "revision > 0 AND total >= 0 AND (applied_event_id IS NULL OR status = 'Aprovado')"));
        quote.HasAlternateKey(row => row.SequenceNumber);
        quote.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        quote.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id });
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Revision }).IsUnique();
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        quote.Property(row => row.Version).IsConcurrencyToken();
        quote.Property(row => row.ValidUntil).HasConversion(date).HasColumnType("date");
        quote.Property(row => row.ContactEmail).HasMaxLength(254);
        quote.Property(row => row.Total).HasPrecision(16, 2);
        quote.Property(row => row.Submission).HasMaxLength(64);
        quote.Property(row => row.Client).HasMaxLength(150);
        quote.Property(row => row.OrderCode).HasMaxLength(5);
        quote.Property(row => row.BatchCode).HasMaxLength(5);
        quote.Property(row => row.Status).HasMaxLength(20);
        quote.Property(row => row.CreatedBy).HasMaxLength(150);
        quote.Property(row => row.Presenter).HasMaxLength(150);
        quote.Property(row => row.Reviewer).HasMaxLength(150);
        quote.Property(row => row.Respondent).HasMaxLength(150);
        quote.Property(row => row.Method).HasMaxLength(25);
        quote.Property(row => row.Note).HasMaxLength(500);
        quote.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatedActorId).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.AppliedEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var line = model.Entity<WorkshopQuoteLine>().ToTable("orcamento_oficina_item", table => table.HasCheckConstraint(db.Table("orc_item_oficina_valido"),
            "number > 0 AND amount >= 0 AND ((asset_id IS NULL AND inspection_event_id IS NULL) "
            + "OR (asset_id IS NOT NULL AND inspection_event_id IS NOT NULL))"));
        line.HasKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.QuoteId, row.Number });
        line.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.QuoteId, row.AssetId }).IsUnique();
        line.Property(row => row.Serial).HasMaxLength(150);
        line.Property(row => row.InspectionResult).HasMaxLength(35);
        line.Property(row => row.Service).HasMaxLength(25);
        line.Property(row => row.Description).HasMaxLength(500);
        line.Property(row => row.Amount).HasPrecision(16, 2);
        line.HasOne<WorkshopQuote>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.QuoteId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<ExtinguisherInspection>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AssetId, EventId = row.InspectionEventId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
