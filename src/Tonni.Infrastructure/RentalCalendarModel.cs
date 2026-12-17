using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalCalendarModel
{
    public static void Configure(ModelBuilder model)
    {
        var settings = model.Entity<RentalCalendarSettings>().ToTable("agenda_google_locacao");
        settings.HasKey(row => new { row.CompanyId, row.BranchId });
        settings.Property(row => row.CalendarId).HasMaxLength(254);
        settings.Property(row => row.Version).IsConcurrencyToken();
        settings.HasIndex(row => row.CalendarId).IsUnique();

        var item = model.Entity<RentalCalendarItem>().ToTable("agenda_google_evento");
        item.HasKey(row => new { row.CompanyId, row.BranchId, row.Kind, row.SourceId });
        item.Property(row => row.Kind).HasMaxLength(16);
        item.Property(row => row.Fingerprint).HasMaxLength(64);
        item.HasOne<RentalCalendarSettings>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId }).OnDelete(DeleteBehavior.Restrict);
    }
}
