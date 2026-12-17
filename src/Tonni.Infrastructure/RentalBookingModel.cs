using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalBookingModel
{
    internal static void Configure(ModelBuilder model, ValueConverter<DateOnly, DateTime> day, string quoteScope, string reservationScope)
    {
        model.Entity<RentalQuote>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasName(quoteScope);
        var booking = model.Entity<RentalBooking>().ToTable("reserva_carteira");
        booking.Property(row => row.Id).ValueGeneratedNever();
        booking.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        booking.HasAlternateKey(row => row.Number);
        booking.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        booking.Property(row => row.Starts).HasConversion(day).HasColumnType("date");
        booking.Property(row => row.Ends).HasConversion(day).HasColumnType("date");
        booking.Property(row => row.ValidUntil).HasConversion(value => value.HasValue ? value.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null).HasColumnType("date");
        booking.Property(row => row.AgreedAmount).HasPrecision(14, 2);
        booking.Property(row => row.Version).IsConcurrencyToken();
        booking.Property(row => row.Reason).HasMaxLength(500);
        booking.Property(row => row.CancelledBy).HasMaxLength(150);
        booking.Property(row => row.CreateHash).HasMaxLength(64);
        booking.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        booking.HasIndex(row => new { row.CompanyId, row.BranchId, row.QuoteId }).IsUnique();
        booking.HasIndex(row => new { row.CompanyId, row.BranchId, row.Confirmed, row.Cancelled, row.ValidUntil });
        booking.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        booking.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        booking.HasOne<RentalQuote>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.QuoteId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        booking.HasOne<Account>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);

        var item = model.Entity<RentalBookingItem>().ToTable("reserva_carteira_item");
        item.Property(row => row.Id).ValueGeneratedNever();
        item.Property(row => row.Code).HasMaxLength(300);
        item.Property(row => row.Name).HasMaxLength(150);
        item.HasIndex(row => new { row.CompanyId, row.BranchId, row.BookingId, row.Code }).IsUnique();
        item.HasIndex(row => new { row.CompanyId, row.BranchId, row.Code });
        item.HasOne<RentalBooking>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.BookingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<CatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AssetId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var amendment = model.Entity<RentalAmendment>().ToTable("alteracao_contrato_locacao");
        amendment.Property(row => row.Id).ValueGeneratedNever();
        amendment.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        amendment.HasAlternateKey(row => row.Number);
        amendment.Property(row => row.Kind).HasMaxLength(20);
        amendment.Property(row => row.PreviousEnd).HasConversion(day).HasColumnType("date");
        amendment.Property(row => row.NewEnd).HasConversion(value => value.HasValue ? value.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null).HasColumnType("date");
        amendment.Property(row => row.Extra).HasPrecision(14, 2);
        amendment.Property(row => row.Reason).HasMaxLength(500);
        amendment.Property(row => row.Author).HasMaxLength(150);
        amendment.Property(row => row.CreateHash).HasMaxLength(64);
        amendment.Property(row => row.Version).IsConcurrencyToken();
        amendment.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Applied });
        amendment.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        amendment.HasOne<RentalBooking>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.BookingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        amendment.HasOne<Account>().WithMany().HasForeignKey(row => row.AppliedBy).OnDelete(DeleteBehavior.Restrict);

        var delivery = model.Entity<RentalDelivery>().ToTable("agenda_entrega_locacao");
        delivery.Property(row => row.Id).ValueGeneratedNever();
        delivery.Property(row => row.Version).IsConcurrencyToken();
        delivery.Property(row => row.Responsible).HasMaxLength(150);
        delivery.Property(row => row.Address).HasMaxLength(300);
        delivery.Property(row => row.CancellationReason).HasMaxLength(500);
        delivery.Property(row => row.CreateHash).HasMaxLength(64);
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.ScheduledAt });
        delivery.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<RentalBooking>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.BookingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.CompletedEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<Account>().WithMany().HasForeignKey(row => row.ResponsibleId).OnDelete(DeleteBehavior.Restrict);

        model.Entity<Reservation>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).HasName(reservationScope);
        var returned = model.Entity<RentalReturnedUnit>().ToTable("devolucao_unidade_locacao");
        returned.Property(row => row.CleaningRequired).HasDefaultValue(false);
        returned.Property(row => row.Id).ValueGeneratedNever();
        returned.Property(row => row.ReturnedOn).HasConversion(day).HasColumnType("date");
        returned.Property(row => row.ExpectedOn).HasConversion(day).HasColumnType("date");
        returned.Property(row => row.Condition).HasMaxLength(20);
        returned.Property(row => row.Destination).HasMaxLength(30);
        returned.Property(row => row.Notes).HasMaxLength(2000);
        returned.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.InspectionEventId });
        returned.HasOne<Reservation>().WithOne().HasForeignKey<RentalReturnedUnit>(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasPrincipalKey<Reservation>(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        returned.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.ReturnEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        returned.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.InspectionEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
