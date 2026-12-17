using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstWorkScheduleModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var schedule = model.Entity<SstWorkSchedule>().ToTable("jornada_trabalho", table =>
            table.HasCheckConstraint("sst_jornada_periodo_check", "`starts_on` <= `ends_on` AND `weekdays` <= 127"));
        schedule.Property(row => row.StartsOn).HasConversion(date).HasColumnType("date");
        schedule.Property(row => row.EndsOn).HasConversion(date).HasColumnType("date");
        schedule.Property(row => row.Weekdays).HasColumnType("tinyint unsigned");
        schedule.Property(row => row.Exceptions).HasColumnType("json");
        schedule.Property(row => row.Version).IsConcurrencyToken();
        schedule.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        schedule.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active, row.StartsOn, row.EndsOn });
        schedule.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.WorkerId, row.StartsOn });
        schedule.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id })
            .HasConstraintName("sst_jornada_trabalhador_fk").OnDelete(DeleteBehavior.Restrict);
    }
}
