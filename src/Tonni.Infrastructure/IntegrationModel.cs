using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class IntegrationModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var integration = model.Entity<CompanyIntegration>().ToTable("integracao");
        integration.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        integration.HasIndex(row => new { row.CompanyId, row.BranchId, row.Connector }).IsUnique();
        integration.HasIndex(row => new { row.CompanyId, row.BranchId, row.CreatedBy, row.CreateOperation }).IsUnique();
        integration.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        integration.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        integration.Property(row => row.Connector).HasMaxLength(35);
        integration.Property(row => row.Environment).HasMaxLength(20);
        integration.Property(row => row.Reference).HasMaxLength(48);
        integration.Property(row => row.Version).IsConcurrencyToken();

        var check = model.Entity<IntegrationCheck>().ToTable("integracao_verificacao");
        check.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.IntegrationId, row.Id });
        check.HasIndex(row => new { row.CompanyId, row.BranchId, row.IntegrationId, row.Requested });
        check.HasIndex(row => new { row.CompanyId, row.BranchId, row.ActorId, row.OperationId }).IsUnique();
        check.HasOne<CompanyIntegration>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.IntegrationId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        check.HasOne<IntegrationCheck>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.IntegrationId, Id = row.PreviousId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.IntegrationId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("integracao_retentativa_fk"));
        check.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        check.Property(row => row.Actor).HasMaxLength(150);
        check.Property(row => row.Environment).HasMaxLength(20);
        check.Property(row => row.Result).HasMaxLength(40);

        var attempt = model.Entity<IntegrationAttempt>().ToTable("integracao_tentativa");
        attempt.HasKey(row => new { row.CompanyId, row.BranchId, row.IntegrationId, row.CheckId, row.Number });
        attempt.HasOne<IntegrationCheck>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.IntegrationId, Id = row.CheckId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.IntegrationId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        attempt.Property(row => row.Result).HasMaxLength(40);
        attempt.Property(row => row.Message).HasMaxLength(300);
    }
}
