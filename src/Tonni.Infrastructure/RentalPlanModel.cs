using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalPlanModel
{
    public static void Configure(ModelBuilder model, ValueConverter<DateOnly, DateTime> date)
    {
        var plan = model.Entity<RentalPlan>().ToTable("meu_plano");
        plan.HasKey(row => row.CompanyId);
        plan.Property(row => row.Name).HasMaxLength(100);
        plan.Property(row => row.StartsOn).HasConversion(date).HasColumnType("date");
        plan.Property(row => row.EndsOn).HasConversion(date).HasColumnType("date");
        plan.Property(row => row.UpdatedBy).HasMaxLength(100);
        plan.Property(row => row.Version).IsConcurrencyToken();

        var invoice = model.Entity<RentalPlanInvoice>().ToTable("meu_plano_fatura");
        invoice.Property(row => row.Number).HasColumnType("smallint unsigned");
        invoice.Property(row => row.Reference).HasMaxLength(64);
        invoice.Property(row => row.PlanName).HasMaxLength(100);
        invoice.Property(row => row.Period).HasConversion(date).HasColumnType("date");
        invoice.Property(row => row.DueOn).HasConversion(date).HasColumnType("date");
        invoice.Property(row => row.Amount).HasPrecision(12, 2);
        invoice.Property(row => row.Received).HasPrecision(12, 2);
        invoice.Property(row => row.PixReceiver).HasMaxLength(25);
        invoice.Property(row => row.PixCity).HasMaxLength(15);
        invoice.Property(row => row.ProtectedPixKey).HasMaxLength(512);
        invoice.Property(row => row.IssuedBy).HasMaxLength(100);
        invoice.Property(row => row.CancelledBy).HasMaxLength(100);
        invoice.Property(row => row.CancellationReason).HasMaxLength(300);
        invoice.Property(row => row.Version).IsConcurrencyToken();
        invoice.HasAlternateKey(row => new { row.CompanyId, row.Id });
        invoice.HasIndex(row => new { row.CompanyId, row.Reference }).IsUnique();
        invoice.HasIndex(row => new { row.CompanyId, row.Number }).IsUnique();
        invoice.HasIndex(row => new { row.CompanyId, row.DueOn });
        invoice.HasIndex(row => new { row.CompanyId, row.Period });
        invoice.HasOne<RentalPlan>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Restrict);

        var payment = model.Entity<RentalPlanPayment>().ToTable("meu_plano_pagamento");
        payment.Property(row => row.Reference).HasMaxLength(64);
        payment.Property(row => row.Method).HasMaxLength(20);
        payment.Property(row => row.PaidOn).HasConversion(date).HasColumnType("date");
        payment.Property(row => row.Amount).HasPrecision(12, 2);
        payment.Property(row => row.RecordedBy).HasMaxLength(100);
        payment.Property(row => row.ReversedBy).HasMaxLength(100);
        payment.Property(row => row.ReversalReason).HasMaxLength(300);
        payment.HasIndex(row => new { row.CompanyId, row.Reference }).IsUnique();
        payment.HasOne<RentalPlanInvoice>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.InvoiceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
