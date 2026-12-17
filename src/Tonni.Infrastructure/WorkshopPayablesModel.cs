using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopPayablesModel
{
    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var payable = model.Entity<WorkshopPayable>();
        payable.ToTable("conta_pagar").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        payable.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("conta_pagar_numero_unico"));
        payable.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        payable.Property(row => row.SupplierName).HasMaxLength(150);
        payable.Property(row => row.Description).HasMaxLength(250);
        payable.Property(row => row.Reference).HasMaxLength(150);
        payable.Property(row => row.Total).HasPrecision(16, 2);
        payable.Property(row => row.IssuedOn).HasConversion(date).HasColumnType("date");
        payable.Property(row => row.CancelReason).HasMaxLength(350);
        payable.Property(row => row.Version).IsConcurrencyToken();
        if (db.ProductSlug == "locacao") payable.Property(row => row.DreLine).HasMaxLength(24);
        else payable.Ignore(row => row.DreLine);
        if (db.ProductSlug == "extintores") WorkshopExpenseModel.Configure(model, db, date);
        else
        {
            payable.Ignore(row => row.ExpenseCategory);
            payable.Ignore(row => row.ExpensePlanId);
            payable.Ignore(row => row.ExpenseDueOn);
        }
        payable.HasIndex(row => new { row.CompanyId, row.BranchId, row.PurchaseId }).IsUnique();
        if (db.ProductSlug == "agua-e-gas")
        {
            payable.HasOne<WaterSupplier>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SupplierId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            payable.HasOne<WaterPurchase>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PurchaseId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        }
        else
        {
            payable.HasOne<WorkshopSupplier>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SupplierId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            if (db.ProductSlug == "extintores")
                payable.HasOne<WorkshopPurchase>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PurchaseId })
                    .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            if (db.ProductSlug == "locacao")
                payable.HasOne<RentalPurchase>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PurchaseId })
                    .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
                    .HasConstraintName(db.Table("pagar_compra_locacao_fk"));
        }

        var part = model.Entity<WorkshopPayablePart>();
        part.ToTable("conta_pagar_parcela").HasKey(row => new { row.CompanyId, row.BranchId, row.PayableId, row.Number });
        part.Property(row => row.DueOn).HasConversion(date).HasColumnType("date");
        part.Property(row => row.Amount).HasPrecision(16, 2);
        part.Property(row => row.Paid).HasPrecision(16, 2);
        part.HasIndex(row => new { row.CompanyId, row.BranchId, row.DueOn });
        part.HasOne<WorkshopPayable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PayableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var payment = model.Entity<WorkshopPayablePayment>();
        payment.ToTable("conta_pagar_pagamento").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.PayableId, row.Number, row.Id });
        payment.Property(row => row.PaidOn).HasConversion(date).HasColumnType("date");
        payment.Property(row => row.Amount).HasPrecision(16, 2);
        payment.Property(row => row.Method).HasMaxLength(40);
        payment.Property(row => row.Reference).HasMaxLength(350);
        payment.HasIndex(row => new { row.CompanyId, row.BranchId, row.ReversesId }).IsUnique();
        payment.HasOne<WorkshopPayablePart>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.PayableId, row.Number })
            .OnDelete(DeleteBehavior.Restrict);
        payment.HasOne<WorkshopPayablePayment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.PayableId, row.Number, Id = row.ReversesId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.PayableId, row.Number, row.Id }).OnDelete(DeleteBehavior.Restrict);
        payment.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
