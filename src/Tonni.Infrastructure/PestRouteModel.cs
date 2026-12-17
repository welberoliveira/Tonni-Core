using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestRouteModel
{
    public static void Configure(ModelBuilder model)
    {
        var resource = model.Entity<PestFieldResource>().ToTable("manejo_recurso");
        resource.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        resource.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        resource.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        resource.HasIndex(row => new { row.CompanyId, row.BranchId, row.Kind, row.Identification }).IsUnique();
        resource.Property(row => row.Identification).HasMaxLength(120);
        resource.Property(row => row.Kind).HasMaxLength(20);
        resource.Property(row => row.Notes).HasMaxLength(1500);
        resource.Property(row => row.Version).IsConcurrencyToken();
        resource.HasOne<Account>().WithMany().HasForeignKey(row => row.ResponsibleId).OnDelete(DeleteBehavior.Restrict);

        var member = model.Entity<PestResourceMember>().ToTable("manejo_recurso_membro");
        member.HasIndex(row => new { row.CompanyId, row.BranchId, row.ResourceId, row.AccountId }).IsUnique();
        member.HasOne<PestFieldResource>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ResourceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        member.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);

        var route = model.Entity<PestRoute>().ToTable("manejo_roteiro");
        route.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        route.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        route.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        route.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day, row.TeamId, row.Status });
        route.Property(row => row.Day).HasConversion(new ValueConverter<DateOnly, DateTime>(
            day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date))).HasColumnType("date");
        route.Property(row => row.Team).HasMaxLength(120);
        route.Property(row => row.Vehicle).HasMaxLength(120);
        route.Property(row => row.Status).HasMaxLength(20);
        route.Property(row => row.Reason).HasMaxLength(400);
        route.Property(row => row.Version).IsConcurrencyToken();
        route.HasOne<PestFieldResource>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.TeamId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        route.HasOne<PestFieldResource>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.VehicleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var stop = model.Entity<PestRouteStop>().ToTable("manejo_roteiro_parada");
        stop.HasIndex(row => new { row.CompanyId, row.BranchId, row.RouteId, row.Position }).IsUnique();
        stop.HasIndex(row => new { row.CompanyId, row.BranchId, row.RouteId, row.VisitId }).IsUnique();
        stop.HasIndex(row => new { row.CompanyId, row.BranchId, row.VisitId });
        stop.Property(row => row.Client).HasMaxLength(180);
        stop.Property(row => row.Site).HasMaxLength(300);
        stop.Property(row => row.Technician).HasMaxLength(150);
        stop.HasOne<PestRoute>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RouteId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        stop.HasOne<PestVisit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.VisitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
