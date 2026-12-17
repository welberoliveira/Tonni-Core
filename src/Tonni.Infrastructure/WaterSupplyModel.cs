using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WaterSupplyModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var contract = model.Entity<WaterSupplyContract>().ToTable("contrato_fornecimento", table => table.HasCheckConstraint(
            db.Table("fornecimento_valido"), "quantity > 0 AND unit_price > 0 AND delivery_fee >= 0 AND period_amount >= 0 AND first_billing BETWEEN starts_on AND ends_on"));
        contract.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        contract.HasAlternateKey(row => row.SequenceNumber);
        contract.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        contract.HasIndex(row => new { row.CompanyId, row.BranchId, row.CreatedBy, row.CreateOperation }).IsUnique();
        contract.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.EndsOn });
        contract.Property(row => row.Version).IsConcurrencyToken();
        contract.Property(row => row.ClientName).HasMaxLength(150);
        contract.Property(row => row.ProductName).HasMaxLength(150);
        contract.Property(row => row.BillingPeriod).HasMaxLength(24);
        contract.Property(row => row.Terms).HasMaxLength(1500);
        contract.Property(row => row.CloseReason).HasMaxLength(300);
        contract.Property(row => row.CreateStamp).HasMaxLength(64);
        contract.Property(row => row.UnitPrice).HasPrecision(16, 2);
        contract.Property(row => row.DeliveryFee).HasPrecision(16, 2);
        contract.Property(row => row.PeriodAmount).HasPrecision(16, 2);
        contract.Property(row => row.FirstBilling).HasConversion(date).HasColumnType("date");
        contract.Property(row => row.StartsOn).HasConversion(date).HasColumnType("date");
        contract.Property(row => row.EndsOn).HasConversion(date).HasColumnType("date");
        contract.Property(row => row.BillingFrom).HasConversion(date).HasColumnType("date");
        contract.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        contract.HasOne<StockItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProductId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        contract.HasOne<WaterVesselLoan>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LoanId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        contract.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);

        var quote = model.Entity<WaterSupplyQuote>().ToTable("contrato_fornecimento_orcamento", table =>
            table.HasCheckConstraint(db.Table("fornecimento_orcamento_valido"), "number > 0 AND contract_version > 0 AND settings_version > 0"));
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.ContractId, row.Number }).IsUnique();
        quote.Property(row => row.ValidThrough).HasConversion(date).HasColumnType("date");
        quote.Property(row => row.ReplyTo).HasMaxLength(254);
        quote.Property(row => row.Pdf).HasColumnType("longblob");
        quote.HasOne<WaterSupplyContract>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ContractId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        var order = model.Entity<WaterSupplyOrder>().ToTable("contrato_fornecimento_ordem");
        order.HasKey(row => new { row.CompanyId, row.BranchId, row.OrderId });
        order.HasIndex(row => new { row.CompanyId, row.BranchId, row.ContractId, row.DeliveryDay }).IsUnique();
        order.Property(row => row.DeliveryDay).HasConversion(date).HasColumnType("date");
        order.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        order.HasOne<WaterSupplyContract>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ContractId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var charge = model.Entity<WaterSupplyCharge>().ToTable("contrato_fornecimento_cobranca");
        charge.HasKey(row => new { row.CompanyId, row.BranchId, row.ContractId, row.Period });
        charge.Property(row => row.Period).HasConversion(date).HasColumnType("date");
        charge.HasIndex(row => new { row.CompanyId, row.BranchId, row.ReceivableId }).IsUnique();
        charge.HasOne<WaterSupplyContract>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ContractId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        charge.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
