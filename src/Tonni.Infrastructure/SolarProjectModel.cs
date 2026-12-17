using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarProjectModel
{
    internal static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), time => DateOnly.FromDateTime(time));
        var acceptance = model.Entity<SolarAcceptance>().ToTable("aceite_solar");
        acceptance.Property(row => row.Id).ValueGeneratedNever();
        acceptance.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        acceptance.Property(row => row.Version).IsConcurrencyToken();
        acceptance.Property(row => row.Responsible).HasMaxLength(150);
        acceptance.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        acceptance.Property(row => row.Notes).HasMaxLength(1500);
        acceptance.Property(row => row.ProofName).HasMaxLength(160);
        acceptance.Property(row => row.ProofMedia).HasMaxLength(50);
        acceptance.Property(row => row.ProofContent).HasColumnType("mediumblob");
        acceptance.Property(row => row.CreateHash).HasMaxLength(64);
        acceptance.HasAlternateKey(row => row.Number);
        acceptance.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id });
        acceptance.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.ProposalRevisionId }).IsUnique();
        acceptance.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.EventId }).IsUnique();
        acceptance.HasOne<SolarProposalRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.ProposalRevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        acceptance.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var project = model.Entity<SolarProject>().ToTable("projeto_fotovoltaico");
        project.Property(row => row.Id).ValueGeneratedNever();
        project.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        project.Property(row => row.Version).IsConcurrencyToken();
        project.Property(row => row.Title).HasMaxLength(120);
        project.Property(row => row.Responsible).HasMaxLength(150);
        project.Property(row => row.Start).HasConversion(date).HasColumnType("date");
        project.Property(row => row.Due).HasConversion(date).HasColumnType("date");
        project.Property(row => row.Tasks).HasColumnType("json");
        project.Property(row => row.Scope).HasColumnType("json");
        project.Property(row => row.CreateHash).HasMaxLength(64);
        project.HasAlternateKey(row => row.Number);
        project.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id });
        project.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        project.HasOne<SolarAcceptance>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.AcceptanceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        project.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.RegisteredEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        project.HasOne<Account>().WithMany().HasForeignKey(row => row.ResponsibleId).OnDelete(DeleteBehavior.Restrict);

        var task = model.Entity<SolarInstallationTask>().ToTable("instalacao_solar_tarefa");
        task.Property(row => row.Id).ValueGeneratedNever();
        task.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        task.Property(row => row.Version).IsConcurrencyToken();
        task.Property(row => row.Title).HasMaxLength(150);
        task.Property(row => row.Team).HasMaxLength(150);
        task.Property(row => row.Checklist).HasMaxLength(1000);
        task.Property(row => row.Report).HasMaxLength(1500);
        task.Property(row => row.Cancellation).HasMaxLength(300);
        task.Property(row => row.CreateHash).HasMaxLength(64);
        task.HasAlternateKey(row => row.Number);
        task.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        task.HasIndex(row => new { row.CompanyId, row.BranchId, row.Starts });
        task.HasIndex(row => new { row.CompanyId, row.BranchId, row.AssignedId, row.Starts });
        task.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.ProjectId });
        task.HasOne<SolarProject>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.ProjectId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        task.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.CompletionEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        task.HasOne<Account>().WithMany().HasForeignKey(row => row.CompletedBy).OnDelete(DeleteBehavior.Restrict);
        task.HasOne<Account>().WithMany().HasForeignKey(row => row.AssignedId).OnDelete(DeleteBehavior.Restrict);

        var photo = model.Entity<SolarInstallationPhoto>().ToTable("instalacao_solar_foto");
        photo.Property(row => row.Name).HasMaxLength(160);
        photo.Property(row => row.Media).HasMaxLength(50);
        photo.Property(row => row.Content).HasColumnType("mediumblob");
        photo.HasIndex(row => new { row.CompanyId, row.BranchId, row.TaskId, row.Position }).IsUnique();
        photo.HasOne<SolarInstallationTask>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.TaskId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
