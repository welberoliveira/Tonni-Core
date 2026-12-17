using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarProposalModel
{
    internal static void Configure(ModelBuilder model, TonniDb db)
    {
        var proposal = model.Entity<SolarProposal>().ToTable("proposta_solar");
        proposal.Property(row => row.Id).ValueGeneratedNever();
        proposal.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        proposal.HasAlternateKey(row => row.Number);
        proposal.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id });
        proposal.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        proposal.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SolarProposalRevision>().ToTable("proposta_solar_revisao");
        revision.Property(row => row.Id).ValueGeneratedNever();
        revision.Property(row => row.Version).IsConcurrencyToken();
        revision.Property(row => row.Title).HasMaxLength(120);
        revision.Property(row => row.Snapshot).HasColumnType("json");
        revision.Property(row => row.CreateHash).HasMaxLength(64);
        revision.Property(row => row.ShareHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
        revision.Property(row => row.ShareSecret).HasMaxLength(512);
        revision.Property(row => row.ShareUntil)
            .HasConversion(new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date)))
            .HasColumnType("date");
        revision.HasIndex(row => row.ShareHash).HasDatabaseName(db.Table("proposta_solar_link_unico")).IsUnique();
        revision.Property(row => row.Total).HasPrecision(14, 2);
        revision.Property(row => row.ValidUntil)
            .HasConversion(new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date)))
            .HasColumnType("date");
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProposalId, row.Number }).IsUnique();
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.RegisteredEventId }).IsUnique();
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AcceptedEventId }).IsUnique();
        revision.Property<string?>("ActiveDraft").HasMaxLength(36)
            .HasComputedColumnSql("CASE WHEN published_at IS NULL AND active = 1 THEN proposal_id ELSE NULL END", stored: true);
        revision.HasIndex(nameof(SolarProposalRevision.CompanyId), nameof(SolarProposalRevision.BranchId), "ActiveDraft").IsUnique();
        revision.HasOne<SolarProposal>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.ProposalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.RegisteredEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.AcceptedEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasName("energia_solar_revisao_proposta_ordem_unico");
    }
}
