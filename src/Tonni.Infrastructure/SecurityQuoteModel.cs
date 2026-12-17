using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SecurityQuoteModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        model.Entity<SecuritySite>().HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, item.Id })
            .HasName(db.Table("local_monitorado_cliente_unico"));
        var quote = model.Entity<SecurityQuote>().ToTable("orcamento_tecnico", table => table.HasCheckConstraint(db.Table("orcamento_tecnico_valido"),
            "(total IS NULL OR total > 0) AND ((order_id IS NULL AND conversion_operation IS NULL AND conversion_stamp IS NULL) OR "
            + "(order_id IS NOT NULL AND conversion_operation IS NOT NULL AND conversion_stamp IS NOT NULL))"));
        quote.HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        quote.HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id });
        quote.HasAlternateKey(item => item.Number);
        quote.Property(item => item.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        quote.Property(item => item.Version).IsConcurrencyToken();
        quote.Property(item => item.Client).HasMaxLength(150);
        quote.Property(item => item.Site).HasMaxLength(150);
        quote.Property(item => item.Address).HasMaxLength(250);
        quote.Property(item => item.Reference).HasMaxLength(250);
        quote.Property(item => item.Services).HasMaxLength(2400);
        quote.Property(item => item.Status).HasMaxLength(20);
        quote.Property(item => item.CreateStamp).HasMaxLength(64);
        quote.Property(item => item.ConversionStamp).HasMaxLength(64);
        quote.Property(item => item.Total).HasPrecision(16, 2);
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        quote.Property(item => item.ValidUntil).HasConversion(date).HasColumnType("date");
        quote.HasIndex(item => new { item.CompanyId, item.BranchId, item.CreatedBy, item.Operation }).IsUnique();
        quote.HasIndex(item => new { item.CompanyId, item.BranchId, item.OrderId }).IsUnique();
        quote.HasIndex(item => new { item.CompanyId, item.BranchId, item.ConversionOperation }).IsUnique();
        quote.HasIndex(item => new { item.CompanyId, item.BranchId, item.Status, item.Number });
        quote.HasOne<SecuritySite>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, Id = item.SiteId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<WorkOrder>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.OrderId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<Account>().WithMany().HasForeignKey(item => item.CreatedBy).OnDelete(DeleteBehavior.Restrict);

        var equipment = model.Entity<SecurityQuoteEquipment>().ToTable("orcamento_tecnico_equipamento");
        equipment.HasKey(item => new { item.CompanyId, item.BranchId, item.QuoteId, item.SystemId });
        equipment.Property(item => item.Name).HasMaxLength(150);
        equipment.Property(item => item.Kind).HasMaxLength(40);
        equipment.HasOne<SecurityQuote>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, Id = item.QuoteId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id }).OnDelete(DeleteBehavior.Cascade);
        equipment.HasOne<InstalledSecuritySystem>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, Id = item.SystemId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id }).OnDelete(DeleteBehavior.Restrict);

        var history = model.Entity<SecurityQuoteEvent>().ToTable("orcamento_tecnico_evento");
        history.HasKey(item => new { item.CompanyId, item.BranchId, item.QuoteId, item.Version });
        history.Property(item => item.Author).HasMaxLength(150);
        history.Property(item => item.Status).HasMaxLength(20);
        history.Property(item => item.Note).HasMaxLength(400);
        history.HasOne<SecurityQuote>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.QuoteId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<Account>().WithMany().HasForeignKey(item => item.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
