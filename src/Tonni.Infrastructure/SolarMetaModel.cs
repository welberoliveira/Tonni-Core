using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarMetaModel
{
    internal static void Configure(ModelBuilder model)
    {
        var connection = model.Entity<SolarMetaConnection>().ToTable("conexao_meta_solar");
        connection.HasKey(row => new { row.CompanyId, row.BranchId });
        connection.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        connection.Property(row => row.Version).IsConcurrencyToken();
        connection.Property(row => row.Credential).HasMaxLength(3600);
        connection.Property(row => row.AssetsJson).HasColumnType("json");

        var lead = model.Entity<SolarMetaLead>().ToTable("contato_meta_solar");
        lead.HasAlternateKey(row => row.Number);
        lead.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        lead.HasIndex(row => new { row.CompanyId, row.BranchId, row.FacebookPage, row.ExternalId }).IsUnique();
        lead.HasIndex(row => new { row.CompanyId, row.BranchId, row.Archived, row.Number });
        lead.Property(row => row.FacebookPage).HasMaxLength(25);
        lead.Property(row => row.ExternalId).HasMaxLength(25);
        lead.Property(row => row.FormId).HasMaxLength(25);
        lead.Property(row => row.FormName).HasMaxLength(150);
        lead.Property(row => row.Name).HasMaxLength(150);
        lead.Property(row => row.Contact).HasMaxLength(1500);
        lead.Property(row => row.Version).IsConcurrencyToken();
        lead.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        lead.HasOne<Account>().WithMany().HasForeignKey(row => row.ImportedBy).OnDelete(DeleteBehavior.Restrict);
        lead.HasOne<SolarOpportunity>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OpportunityId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
