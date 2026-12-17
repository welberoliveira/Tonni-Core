using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SecurityReceivableModel
{
    internal static void Configure(ModelBuilder model, TonniDb db)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        WorkshopReceivablesModel.Configure(model, db, date);
        model.Entity<WorkshopReceivable>().HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, item.Id });
        var origin = model.Entity<SecurityReceivableOrigin>().ToTable("recebivel_origem", table =>
            table.HasCheckConstraint(db.Table("recebivel_origem_periodo"), "(contract_id IS NULL) = (period IS NULL)"));
        origin.HasKey(item => new { item.CompanyId, item.BranchId, item.ReceivableId });
        origin.HasIndex(item => new { item.CompanyId, item.BranchId, item.ContractId, item.Period }).IsUnique();
        origin.Property(item => item.Site).HasMaxLength(150);
        origin.Property(item => item.Code).HasMaxLength(12);
        origin.Property(item => item.CreateStamp).HasMaxLength(64);
        origin.Property(item => item.Period).HasConversion(date).HasColumnType("date");
        origin.HasOne<WorkshopReceivable>().WithOne().HasForeignKey<SecurityReceivableOrigin>(item =>
            new { item.CompanyId, item.BranchId, item.ClientUnitId, Id = item.ReceivableId })
            .HasPrincipalKey<WorkshopReceivable>(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        origin.HasOne<SecuritySite>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, Id = item.SiteId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        origin.HasOne<SecurityContract>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, Id = item.ContractId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        origin.HasOne<Account>().WithMany().HasForeignKey(item => item.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
