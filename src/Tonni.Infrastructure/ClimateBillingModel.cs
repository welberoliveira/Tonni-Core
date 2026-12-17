using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateBillingModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var optionalDate = new ValueConverter<DateOnly?, DateTime?>(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null);
        var category = model.Entity<ClimateFinancialCategory>().ToTable("categoria_financeira_clima");
        category.Property(row => row.Id).ValueGeneratedNever();
        category.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Kind, row.Id });
        category.HasIndex(row => new { row.CompanyId, row.BranchId, row.Kind, row.Name }).IsUnique();
        category.Property(row => row.Kind).HasMaxLength(20);
        category.Property(row => row.Name).HasMaxLength(80);
        category.Property(row => row.Version).IsConcurrencyToken();
        category.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var center = model.Entity<ClimateCostCenter>().ToTable("centro_custo_clima");
        center.Property(row => row.Id).ValueGeneratedNever();
        center.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        center.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        center.Property(row => row.Name).HasMaxLength(120);
        center.Property(row => row.Version).IsConcurrencyToken();
        center.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var supplier = model.Entity<ClimateSupplier>().ToTable("fornecedor_clima");
        supplier.Property(row => row.Id).ValueGeneratedNever();
        supplier.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        supplier.HasIndex(row => new { row.CompanyId, row.BranchId, row.TaxId }).IsUnique();
        supplier.Property(row => row.Name).HasMaxLength(150);
        supplier.Property(row => row.TaxId).HasMaxLength(14);
        supplier.Property(row => row.Phone).HasMaxLength(30);
        supplier.Property(row => row.PhoneDigits).HasMaxLength(15);
        supplier.Property(row => row.Version).IsConcurrencyToken();
        supplier.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var recurrence = model.Entity<ClimateBillRecurrence>().ToTable("recorrencia_clima", table =>
            table.HasCheckConstraint("climatizacao_recorrencia_fornecedor_ck", "supplier_id IS NULL OR kind = 'Despesa'"));
        recurrence.Property(row => row.Id).ValueGeneratedNever();
        recurrence.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        recurrence.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active });
        recurrence.Property(row => row.Kind).HasMaxLength(20);
        recurrence.Property(row => row.Description).HasMaxLength(250);
        recurrence.Property(row => row.Category).HasMaxLength(80);
        recurrence.Property(row => row.SupplierName).HasMaxLength(150).HasDefaultValue("");
        recurrence.Property(row => row.CostCenterName).HasMaxLength(120).HasDefaultValue("");
        recurrence.Property(row => row.Amount).HasPrecision(14, 2);
        recurrence.Property(row => row.Frequency).HasMaxLength(15);
        recurrence.Property(row => row.StartsOn).HasConversion(date).HasColumnType("date");
        recurrence.Property(row => row.EndsOn).HasConversion(optionalDate).HasColumnType("date");
        recurrence.Property(row => row.Version).IsConcurrencyToken();
        recurrence.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        recurrence.HasOne<ClimateFinancialCategory>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.Kind, Id = row.FinancialCategoryId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Kind, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_recorrencia_categoria_fk");

        recurrence.HasOne<ClimateSupplier>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SupplierId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_recorrencia_fornecedor_fk");

        recurrence.HasOne<ClimateCostCenter>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CostCenterId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_recorrencia_centro_fk");

        var bill = model.Entity<ClimateBill>().ToTable("lancamento_clima", table =>
        {
            table.HasCheckConstraint("climatizacao_lancamento_fornecedor_ck", "supplier_id IS NULL OR kind = 'Despesa'");
            table.HasCheckConstraint("climatizacao_lancamento_parcela_ck", "((installment_root_id IS NULL AND installment_number IS NULL AND installment_count IS NULL) OR (installment_number IS NOT NULL AND installment_count IS NOT NULL AND installment_count BETWEEN 2 AND 24 AND installment_number BETWEEN 1 AND installment_count AND ((installment_number = 1 AND installment_root_id IS NULL AND submission_hash IS NOT NULL) OR (installment_number > 1 AND installment_root_id IS NOT NULL))))");
        });
        bill.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        bill.HasAlternateKey(row => row.SequenceNumber);
        bill.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.ContractId, row.Competence }).IsUnique();
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.EventId }).IsUnique();
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.RecurrenceId, row.DueOn }).IsUnique()
            .HasDatabaseName("climatizacao_lancamento_recorrencia_vencimento");
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.CommissionCostId }).IsUnique()
            .HasDatabaseName("climatizacao_lancamento_comissao_unico");
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.DueOn });
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.FinancialCategoryId, row.DueOn })
            .HasDatabaseName("climatizacao_lancamento_categoria_data");
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.SupplierId, row.DueOn })
            .HasDatabaseName("climatizacao_lancamento_fornecedor_data");
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.CostCenterId, row.DueOn })
            .HasDatabaseName("climatizacao_lancamento_centro_data");
        bill.Property(row => row.Kind).HasMaxLength(20);
        bill.Property(row => row.ClientName).HasMaxLength(150);
        bill.Property(row => row.Description).HasMaxLength(250);
        bill.Property(row => row.Note).HasMaxLength(1000);
        bill.Property(row => row.SubmissionHash).HasMaxLength(64);
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.InstallmentRootId, row.InstallmentNumber }).IsUnique()
            .HasDatabaseName("climatizacao_lancamento_parcela_unica");
        bill.HasOne<ClimateBill>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.InstallmentRootId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("climatizacao_lancamento_parcela_fk").OnDelete(DeleteBehavior.Restrict);
        bill.Property(row => row.Category).HasMaxLength(80).HasDefaultValue("");
        bill.Property(row => row.SupplierName).HasMaxLength(150).HasDefaultValue("");
        bill.Property(row => row.CostCenterName).HasMaxLength(120).HasDefaultValue("");
        bill.Property(row => row.CancelReason).HasMaxLength(350);
        bill.Property(row => row.IssuedOn).HasConversion(date).HasColumnType("date");
        bill.Property(row => row.DueOn).HasConversion(date).HasColumnType("date");
        bill.Property(row => row.Competence).HasConversion(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null).HasColumnType("date");
        bill.Property(row => row.Amount).HasPrecision(14, 2);
        bill.Property(row => row.Settled).HasPrecision(14, 2);
        bill.Property(row => row.Version).IsConcurrencyToken();
        bill.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        bill.HasOne<ClimateContract>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ContractId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        bill.HasOne<ClimateContractRenewal>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ContractId, Id = row.ContractRenewalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ContractId, row.Id })
            .HasConstraintName("climatizacao_mensalidade_renovacao_fk").OnDelete(DeleteBehavior.Restrict);
        bill.HasOne<ClimateBillRecurrence>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RecurrenceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName("climatizacao_lancamento_recorrencia_fk")
            .OnDelete(DeleteBehavior.Restrict);
        bill.HasOne<ClimateCostEntry>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CommissionCostId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName("climatizacao_lancamento_comissao_fk")
            .OnDelete(DeleteBehavior.Restrict);
        bill.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        bill.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        bill.HasOne<ClimateFinancialCategory>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.Kind, Id = row.FinancialCategoryId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Kind, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_lancamento_categoria_fk");

        bill.HasOne<ClimateSupplier>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SupplierId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_lancamento_fornecedor_fk");

        bill.HasOne<ClimateCostCenter>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CostCenterId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_lancamento_centro_fk");

        var account = model.Entity<ClimateCashAccount>().ToTable("caixa_conta_clima");
        account.Property(row => row.Id).ValueGeneratedNever();
        account.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        account.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        account.Property(row => row.Name).HasMaxLength(100);
        account.Property(row => row.Kind).HasMaxLength(24);
        account.Property(row => row.OpeningOn).HasConversion(optionalDate).HasColumnType("date");
        account.Property(row => row.OpeningBalance).HasPrecision(14, 2);
        account.Property(row => row.Version).IsConcurrencyToken();
        account.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var movement = model.Entity<ClimateSettlement>().ToTable("baixa_clima");
        movement.Property(row => row.Id).ValueGeneratedNever();
        movement.HasAlternateKey(row => row.SequenceNumber);
        movement.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        movement.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.BillId, row.Id });
        movement.HasIndex(row => row.ReversesId).IsUnique();
        movement.HasOne<ClimateBill>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.BillId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<ClimateSettlement>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.BillId, Id = row.ReversesId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.BillId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<ClimateCashAccount>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CashAccountId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName("climatizacao_baixa_conta_fk")
            .OnDelete(DeleteBehavior.Restrict);
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.CashAccountId, row.PaidOn })
            .HasDatabaseName("climatizacao_baixa_conta_data");
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.PaidOn })
            .HasDatabaseName("climatizacao_baixa_periodo");
        movement.Property(row => row.PaidOn).HasConversion(date).HasColumnType("date");
        movement.Property(row => row.Amount).HasPrecision(14, 2);
        movement.Property(row => row.Method).HasMaxLength(30);
        movement.Property(row => row.Note).HasMaxLength(250);
        movement.Property(row => row.Actor).HasMaxLength(150);
    }
}
