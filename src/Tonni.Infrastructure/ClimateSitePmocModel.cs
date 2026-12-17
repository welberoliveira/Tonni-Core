using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateSitePmocModel
{
    internal static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var sitePlan = model.Entity<ClimateSiteMaintenanceEdition>().ToTable("plano_local_clima_emissao");
        sitePlan.Property(row => row.Id).ValueGeneratedNever();
        sitePlan.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        sitePlan.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlaceId, row.Number });
        sitePlan.Property(row => row.Category).HasMaxLength(60);
        sitePlan.Property(row => row.ValidUntil).HasConversion(date).HasColumnType("date");
        sitePlan.Property(row => row.Digest).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        sitePlan.Property(row => row.Author).HasMaxLength(150);
        sitePlan.Property(row => row.RevocationReason).HasMaxLength(400);
        sitePlan.Property(row => row.VerificationHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        sitePlan.HasIndex(row => row.VerificationHash).IsUnique().HasDatabaseName("climatizacao_plano_clima_verificacao");
        sitePlan.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlaceId, row.IncludesCost, row.ReplacesId })
            .IsUnique().HasDatabaseName("climatizacao_plano_clima_sucessor");
        sitePlan.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.PlaceId, row.IncludesCost, row.Id })
            .HasName("climatizacao_plano_clima_revisao_escopo");
        sitePlan.HasOne<ClimateSiteMaintenanceEdition>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.PlaceId, row.IncludesCost, Id = row.ReplacesId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.PlaceId, row.IncludesCost, row.Id })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("clima_plano_revisao_fk");
        sitePlan.Property(row => row.Snapshot).HasColumnType("json");
        sitePlan.Property(row => row.Pdf).HasColumnType("mediumblob");
        sitePlan.HasOne<ClimatePlace>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlaceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        sitePlan.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var plan = model.Entity<ClimateSitePmoc>().ToTable("pmoc_local_clima");
        plan.Property(row => row.Id).ValueGeneratedNever();
        plan.Property(row => row.Version).IsConcurrencyToken();
        plan.Property(row => row.Draft).HasColumnType("json");
        plan.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        plan.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        plan.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlaceId }).IsUnique();
        plan.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        plan.HasOne<ClimatePlace>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlaceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var edition = model.Entity<ClimateSitePmocEdition>().ToTable("pmoc_local_clima_emissao");
        edition.Property(row => row.Id).ValueGeneratedNever();
        edition.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        edition.HasIndex(row => new { row.CompanyId, row.BranchId, row.PmocId, row.Revision }).IsUnique();
        edition.Property(row => row.Digest).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        edition.Property(row => row.Snapshot).HasColumnType("json");
        edition.Property(row => row.Pdf).HasColumnType("mediumblob");
        edition.Property(row => row.StartsOn).HasConversion(date).HasColumnType("date");
        edition.Property(row => row.ValidUntil).HasConversion(date).HasColumnType("date");
        edition.Property(row => row.Author).HasMaxLength(150);
        edition.Property(row => row.RevocationReason).HasMaxLength(400);
        edition.HasOne<ClimateSitePmoc>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PmocId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        edition.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
