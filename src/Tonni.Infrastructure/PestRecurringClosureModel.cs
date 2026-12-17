using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestRecurringClosureModel
{
    public static void Configure(ModelBuilder model, ValueConverter<DateOnly, DateTime> date)
    {
        var closure = model.Entity<PestRecurringClosure>().ToTable("manejo_recorrencia_encerramento");
        closure.Property(row => row.Id).ValueGeneratedNever();
        closure.Property(row => row.Through).HasConversion(date).HasColumnType("date");
        closure.Property(row => row.Actor).HasMaxLength(180);
        closure.Property(row => row.Reason).HasMaxLength(350);
        closure.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        closure.HasIndex(row => new { row.CompanyId, row.BranchId, row.Through });
        closure.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        closure.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
