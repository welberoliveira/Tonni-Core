using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstPortalModel
{
    public static void Configure(ModelBuilder model)
    {
        var course = model.Entity<SstPortalCourse>().ToTable("treinamento_portal_curso");
        course.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        course.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        course.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        course.Property(row => row.Title).HasMaxLength(150);
        course.Property(row => row.Instructor).HasMaxLength(150);
        course.Property(row => row.Version).IsConcurrencyToken();
        course.HasOne<SstTrainingCourse>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.CatalogId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SstPortalRevision>().ToTable("treinamento_portal_revisao");
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.CourseId, row.Id });
        revision.HasIndex(row => new { row.CourseId, row.Number }).IsUnique();
        revision.Property(row => row.Title).HasMaxLength(150);
        revision.Property(row => row.Instructor).HasMaxLength(150);
        revision.Property(row => row.Acronym).HasMaxLength(25);
        revision.Property(row => row.Curriculum).HasMaxLength(2200);
        revision.Property(row => row.Hours).HasPrecision(6, 2);
        revision.HasOne<SstPortalCourse>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.CourseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<SstTrainingCourse>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.CatalogId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<SstRole>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.RoleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<Account>().WithMany().HasForeignKey(row => row.PublishedBy).OnDelete(DeleteBehavior.Restrict);

        var enrollment = model.Entity<SstPortalEnrollment>().ToTable("treinamento_portal_matricula");
        enrollment.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        enrollment.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        enrollment.HasIndex(row => new { row.CourseId, row.WorkerId, row.CanceledAt });
        enrollment.HasIndex(row => row.CodeHash).IsUnique();
        enrollment.Property(row => row.CodeHash).HasMaxLength(64);
        enrollment.Property(row => row.Worker).HasMaxLength(150);
        enrollment.Property(row => row.Registration).HasMaxLength(150);
        enrollment.Property(row => row.PracticeBy).HasMaxLength(150);
        enrollment.Property(row => row.PracticeNote).HasMaxLength(600);
        enrollment.Property(row => row.Version).IsConcurrencyToken();
        enrollment.HasOne<SstPortalRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.CourseId, Id = row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.CourseId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        enrollment.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        enrollment.HasOne<SstTraining>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.TrainingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        enrollment.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
