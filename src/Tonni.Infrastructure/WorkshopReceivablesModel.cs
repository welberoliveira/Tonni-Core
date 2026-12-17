using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopReceivablesModel
{
    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var receivable = model.Entity<WorkshopReceivable>();
        receivable.ToTable("conta_receber").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        receivable.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("conta_receber_numero_unico"));
        receivable.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        receivable.Property(row => row.ClientName).HasMaxLength(150);
        receivable.Property(row => row.Description).HasMaxLength(250);
        receivable.Property(row => row.Reference).HasMaxLength(150);
        receivable.Property(row => row.ExpectedMethod).HasMaxLength(100);
        receivable.Property(row => row.IssuedOn).HasConversion(date).HasColumnType("date");
        receivable.Property(row => row.DueOn).HasConversion(date).HasColumnType("date");
        receivable.Property(row => row.Amount).HasPrecision(16, 2);
        receivable.Property(row => row.Received).HasPrecision(16, 2);
        receivable.Property(row => row.CancelReason).HasMaxLength(350);
        receivable.Property(row => row.Version).IsConcurrencyToken();
        receivable.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        receivable.HasIndex(row => new { row.CompanyId, row.BranchId, row.DueOn });
        receivable.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        receivable.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        receivable.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.BillingEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var part = model.Entity<WorkshopReceivablePart>();
        part.ToTable("conta_receber_parcela").HasKey(row => new { row.CompanyId, row.BranchId, row.ReceivableId, row.Number });
        part.Property(row => row.DueOn).HasConversion(date).HasColumnType("date");
        part.Property(row => row.Amount).HasPrecision(16, 2);
        part.Property(row => row.Received).HasPrecision(16, 2);
        part.HasIndex(row => new { row.CompanyId, row.BranchId, row.DueOn });
        part.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var payment = model.Entity<WorkshopReceiptPayment>();
        payment.ToTable("conta_receber_baixa").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ReceivableId, row.Id });
        payment.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("conta_receber_baixa_numero_unico"));
        payment.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        payment.Property(row => row.ReceivedOn).HasConversion(date).HasColumnType("date");
        payment.Property(row => row.Amount).HasPrecision(16, 2);
        payment.Property(row => row.Method).HasMaxLength(40);
        payment.Property(row => row.Reference).HasMaxLength(350);
        payment.Property(row => row.CompanyName).HasMaxLength(150);
        payment.Property(row => row.BranchName).HasMaxLength(150);
        payment.Property(row => row.ActorName).HasMaxLength(150);
        if (db.ProductSlug == "agua-e-gas") payment.Property(row => row.ReceiptFooter).HasMaxLength(180);
        else payment.Ignore(row => row.ReceiptFooter);
        payment.HasIndex(row => new { row.CompanyId, row.BranchId, row.ReversesId }).IsUnique();
        payment.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        payment.HasOne<WorkshopReceivablePart>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ReceivableId, Number = row.PartNumber })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName(db.Table("cr_baixa_parcela_fk"));
        payment.HasOne<WorkshopReceiptPayment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ReceivableId, Id = row.ReversesId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ReceivableId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        payment.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        if (db.ProductSlug == "locacao")
        {
            receivable.Property(row => row.RentalChargeTerms).HasColumnType("json");
            receivable.Property(row => row.ClosedPrincipalCharges).HasPrecision(16, 2);
            part.Property(row => row.ClosedPrincipalCharges).HasPrecision(16, 2);
            payment.Property(row => row.PrincipalAmount).HasPrecision(16, 2);
            payment.Property(row => row.PenaltyAmount).HasPrecision(16, 2);
            payment.Property(row => row.LateInterestAmount).HasPrecision(16, 2);
            var policy = model.Entity<RentalLateChargePolicy>();
            policy.ToTable("regra_encargo_locacao").HasKey(row => new { row.CompanyId, row.BranchId });
            policy.Property(row => row.PenaltyRate).HasPrecision(7, 4);
            policy.Property(row => row.MonthlyInterestRate).HasPrecision(7, 4);
            policy.Property(row => row.Version).IsConcurrencyToken();
            policy.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
                .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        }
        else
        {
            receivable.Ignore(row => row.RentalChargeTerms);
            receivable.Ignore(row => row.ClosedPrincipalCharges);
            part.Ignore(row => row.ClosedPrincipalCharges);
            payment.Ignore(row => row.PrincipalAmount);
            payment.Ignore(row => row.PenaltyAmount);
            payment.Ignore(row => row.LateInterestAmount);
        }
    }
}
