using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestCommercialModel
{
    public static void Configure(ModelBuilder model)
    {
        var day = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var opportunity = model.Entity<PestOpportunity>().ToTable("manejo_oportunidade");
        opportunity.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id });
        opportunity.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        opportunity.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        opportunity.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        opportunity.Property(row => row.Client).HasMaxLength(180);
        opportunity.Property(row => row.Contact).HasMaxLength(150);
        opportunity.Property(row => row.Phone).HasMaxLength(35);
        opportunity.Property(row => row.Origin).HasMaxLength(30);
        opportunity.Property(row => row.SellerName).HasMaxLength(180);
        opportunity.Property(row => row.Site).HasMaxLength(240);
        opportunity.Property(row => row.Target).HasMaxLength(160);
        opportunity.Property(row => row.Demand).HasColumnType("text");
        opportunity.Property(row => row.FollowUp).HasConversion(day).HasColumnType("date");
        opportunity.Property(row => row.LossReason).HasMaxLength(400);
        opportunity.Property(row => row.Version).IsConcurrencyToken();

        var conversation = model.Entity<PestConversation>().ToTable("manejo_conversa");
        conversation.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        conversation.HasIndex(row => new { row.CompanyId, row.BranchId, row.OpportunityId, row.Archived, row.Occurred })
            .HasDatabaseName("manejo_conversa_por_oportunidade");
        conversation.HasOne<PestOpportunity>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.OpportunityId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        conversation.Property(row => row.ActorName).HasMaxLength(180);
        conversation.Property(row => row.Channel).HasMaxLength(25);
        conversation.Property(row => row.Summary).HasMaxLength(800);
        conversation.Property(row => row.Version).IsConcurrencyToken();

        var quote = model.Entity<PestQuote>().ToTable("manejo_orcamento");
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.ConversionOperationId }).IsUnique();
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.OpportunityId });
        quote.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<PestOpportunity>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.OpportunityId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.Property(row => row.Client).HasMaxLength(180);
        quote.Property(row => row.SellerName).HasMaxLength(180);
        quote.Property(row => row.Contact).HasMaxLength(150);
        quote.Property(row => row.Site).HasMaxLength(240);
        quote.Property(row => row.Target).HasMaxLength(160);
        quote.Property(row => row.Services).HasColumnType("text");
        quote.Property(row => row.Frequency).HasMaxLength(20);
        quote.Property(row => row.Amount).HasPrecision(13, 2);
        quote.Property(row => row.EstimatedCost).HasPrecision(13, 2);
        quote.Property(row => row.ValidUntil).HasConversion(day).HasColumnType("date");
        quote.Property(row => row.Status).HasMaxLength(20);
        quote.Property(row => row.DecisionNote).HasMaxLength(400);
        quote.Property(row => row.DecidedBy).HasMaxLength(150);
        quote.Property(row => row.Version).IsConcurrencyToken();
    }
}
