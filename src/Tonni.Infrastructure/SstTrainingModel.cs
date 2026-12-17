using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstTrainingModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var group = model.Entity<SstTrainingGroup>().ToTable("treinamento_grupo");
        group.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        group.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Name }).IsUnique();
        group.Property(row => row.Name).HasMaxLength(120);
        group.Property(row => row.Version).IsConcurrencyToken();
        group.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        group.HasOne<SstRole>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.RoleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var course = model.Entity<SstTrainingCourse>().ToTable("treinamento_modelo");
        course.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        course.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Acronym }).IsUnique();
        course.Property(row => row.Title).HasMaxLength(150);
        course.Property(row => row.Acronym).HasMaxLength(25);
        course.Property(row => row.Curriculum).HasMaxLength(2200);
        course.Property(row => row.Hours).HasPrecision(6, 2);
        course.Property(row => row.Version).IsConcurrencyToken();
        course.HasOne<SstTrainingGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var training = model.Entity<SstTraining>().ToTable("treinamento");
        training.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        training.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        training.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        training.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        training.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day });
        training.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        training.Property(row => row.ExpiresOn).HasConversion(date).HasColumnType("date");
        training.Property(row => row.RequestedFor).HasConversion(date).HasColumnType("date");
        training.Property(row => row.Responsible).HasMaxLength(150);
        training.Property(row => row.Establishment).HasMaxLength(150);
        training.Property(row => row.Title).HasMaxLength(150);
        training.Property(row => row.Acronym).HasMaxLength(25);
        training.Property(row => row.Instructor).HasMaxLength(150);
        training.Property(row => row.ClassName).HasMaxLength(100);
        training.Property(row => row.Curriculum).HasMaxLength(2200);
        training.Property(row => row.Hours).HasPrecision(6, 2);
        training.Property(row => row.Status).HasMaxLength(24);
        training.Property(row => row.RequestTitle).HasMaxLength(150);
        training.Property(row => row.RequestNote).HasMaxLength(1000);
        training.Property(row => row.RequestedBy).HasMaxLength(150);
        training.Property(row => row.ClosedBy).HasMaxLength(150);
        training.Property(row => row.CloseNote).HasMaxLength(400);
        training.Property(row => row.Version).IsConcurrencyToken();
        training.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        training.HasOne<SstTrainingCourse>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.CourseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var participant = model.Entity<SstTrainingParticipant>().ToTable("treinamento_participante");
        participant.HasIndex(row => new { row.TrainingId, row.WorkerId }).IsUnique();
        participant.HasIndex(row => new { row.CompanyId, row.BranchId, row.WorkerId });
        participant.Property(row => row.Worker).HasMaxLength(150);
        participant.Property(row => row.Registration).HasMaxLength(150);
        participant.HasOne<SstTraining>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.TrainingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        participant.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var file = model.Entity<SstTrainingFile>().ToTable("treinamento_arquivo");
        file.HasIndex(row => new { row.TrainingId, row.OperationId }).IsUnique();
        file.Property(row => row.Name).HasMaxLength(120);
        file.Property(row => row.ObjectKey).HasMaxLength(180);
        file.Property(row => row.Author).HasMaxLength(150);
        file.HasOne<SstTraining>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.TrainingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var pass = model.Entity<SstTrainingRequestPass>().ToTable("treinamento_solicitacao_codigo");
        pass.HasIndex(row => row.CodeHash).IsUnique();
        pass.HasIndex(row => new { row.CompanyId, row.BranchId, row.TrainingId }).IsUnique();
        pass.HasIndex(row => new { row.CompanyId, row.BranchId, row.Created });
        pass.Property(row => row.CodeHash).HasMaxLength(64).IsFixedLength();
        pass.Property(row => row.Version).IsConcurrencyToken();
        pass.HasOne<Account>().WithMany().HasForeignKey(row => row.IssuerId).OnDelete(DeleteBehavior.Restrict);
        pass.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        pass.HasOne<SstTraining>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.TrainingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
