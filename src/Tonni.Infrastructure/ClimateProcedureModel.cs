using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateProcedureModel
{
    internal static void Configure(ModelBuilder model)
    {
        var procedure = model.Entity<ClimateProcedure>().ToTable("procedimento_clima");
        procedure.Property(row => row.Id).ValueGeneratedNever();
        procedure.Property(row => row.Version).IsConcurrencyToken();
        procedure.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        procedure.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<ClimateProcedureRevision>().ToTable("procedimento_clima_revisao");
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProcedureId, row.Revision }).IsUnique();
        revision.Property(row => row.Name).HasMaxLength(120);
        revision.Property(row => row.Service).HasMaxLength(120);
        revision.Property(row => row.Kind).HasMaxLength(20);
        revision.Property(row => row.Source).HasMaxLength(150);
        revision.Property(row => row.Instructions).HasMaxLength(1100);
        revision.Property(row => row.Sections).HasColumnType("json");
        revision.HasOne<ClimateProcedure>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProcedureId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var link = model.Entity<ClimateOrderProcedure>().ToTable("ordem_procedimento_clima");
        link.HasKey(row => row.OrderId);
        link.HasOne<WorkOrder>().WithOne().HasForeignKey<ClimateOrderProcedure>(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey<WorkOrder>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<ClimateProcedureRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        model.Entity<ClimateRoutine>().HasOne<ClimateProcedure>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProcedureId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("climatizacao_rotina_procedimento_fk").OnDelete(DeleteBehavior.Restrict);
    }
}
