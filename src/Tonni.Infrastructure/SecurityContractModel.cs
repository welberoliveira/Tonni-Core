using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SecurityContractModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var contract = model.Entity<SecurityContract>().ToTable("contrato_manutencao", table =>
            table.HasCheckConstraint(db.Table("contrato_manutencao_vigencia"), "months IN (1,3,12) AND (ends_on IS NULL OR ends_on >= starts_on)"));
        contract.HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        contract.HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id });
        contract.HasAlternateKey(item => item.Number);
        contract.Property(item => item.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        contract.Property(item => item.Version).IsConcurrencyToken();
        contract.Property(item => item.Client).HasMaxLength(150);
        contract.Property(item => item.Site).HasMaxLength(150);
        contract.Property(item => item.Address).HasMaxLength(250);
        contract.Property(item => item.Service).HasMaxLength(2400);
        contract.Property(item => item.Coverage).HasMaxLength(2400);
        contract.Property(item => item.CoveredSystems).HasMaxLength(2000);
        contract.Property(item => item.State).HasMaxLength(20);
        contract.Property(item => item.CreateStamp).HasMaxLength(64);
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        contract.Property(item => item.StartsOn).HasConversion(date).HasColumnType("date");
        contract.Property(item => item.EndsOn).HasConversion(date).HasColumnType("date");
        contract.HasIndex(item => new { item.CompanyId, item.BranchId, item.CreatedBy, item.Operation }).IsUnique();
        contract.HasIndex(item => new { item.CompanyId, item.BranchId, item.QuoteId }).IsUnique();
        contract.HasIndex(item => new { item.CompanyId, item.BranchId, item.State, item.Number });
        contract.HasOne<SecuritySite>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, Id = item.SiteId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        contract.HasOne<SecurityQuote>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, Id = item.QuoteId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        contract.HasOne<Account>().WithMany().HasForeignKey(item => item.CreatedBy).OnDelete(DeleteBehavior.Restrict);

        var history = model.Entity<SecurityContractEvent>().ToTable("contrato_manutencao_evento");
        history.HasKey(item => new { item.CompanyId, item.BranchId, item.ContractId, item.Version });
        history.Property(item => item.State).HasMaxLength(20);
        history.Property(item => item.Note).HasMaxLength(400);
        history.Property(item => item.Author).HasMaxLength(150);
        history.HasOne<SecurityContract>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.ContractId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<Account>().WithMany().HasForeignKey(item => item.ActorId).OnDelete(DeleteBehavior.Restrict);

        var plan = model.Entity<SecurityContractPlan>().ToTable("contrato_manutencao_plano");
        plan.HasKey(item => new { item.CompanyId, item.BranchId, item.PlanId });
        plan.HasOne<SecurityContract>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, Id = item.ContractId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        plan.HasOne<SecurityMaintenancePlan>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.PlanId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
