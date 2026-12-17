using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstExamsModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var exam = model.Entity<SstExam>().ToTable("exame_ocupacional");
        exam.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        exam.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        exam.HasIndex(row => new { row.CompanyId, row.BranchId, row.RecorderId, row.OperationId }).IsUnique();
        exam.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Status });
        exam.HasIndex(row => new { row.CompanyId, row.BranchId, row.WorkerId, row.Day });
        exam.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Day });
        exam.Property(row => row.Worker).HasMaxLength(150);
        exam.Property(row => row.Registration).HasMaxLength(50);
        exam.Property(row => row.Role).HasMaxLength(150);
        exam.Property(row => row.Employer).HasMaxLength(180);
        exam.Property(row => row.Establishment).HasMaxLength(150);
        exam.Property(row => row.Professional).HasMaxLength(150);
        exam.Property(row => row.Kind).HasMaxLength(40);
        exam.Property(row => row.Origin).HasMaxLength(150);
        exam.Property(row => row.Procedure).HasMaxLength(300);
        exam.Property(row => row.Status).HasMaxLength(25);
        exam.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        exam.Property(row => row.PerformedOn).HasConversion(date).HasColumnType("date");
        exam.Property(row => row.Version).IsConcurrencyToken();
        exam.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        exam.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        exam.HasOne<SstProfessional>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProfessionalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        exam.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        exam.HasOne<Account>().WithMany().HasForeignKey(row => row.RecorderId).OnDelete(DeleteBehavior.Restrict);

        var amount = model.Entity<SstExamValueRevision>().ToTable("exame_valor_revisao",
            table => table.HasCheckConstraint("sst_exame_valor_nao_negativo", "amount IS NULL OR amount >= 0"));
        amount.HasIndex(row => new { row.CompanyId, row.BranchId, row.ExamId, row.Number }).IsUnique();
        amount.HasIndex(row => new { row.CompanyId, row.BranchId, row.ExamId, row.OperationId }).IsUnique();
        amount.Property(row => row.Amount).HasPrecision(10, 2);
        amount.Property(row => row.Reason).HasMaxLength(300);
        amount.HasOne<SstExam>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExamId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        amount.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var audio = model.Entity<SstAudiometry>().ToTable("exame_audiometria");
        audio.HasIndex(row => new { row.CompanyId, row.BranchId, row.ExamId }).IsUnique();
        audio.Property(row => row.Readings).HasColumnType("text");
        audio.Property(row => row.Note).HasColumnType("text");
        audio.HasOne<SstExam>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExamId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        audio.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var classification = model.Entity<SstExamClassification>().ToTable("exame_classificacao");
        classification.HasIndex(row => new { row.CompanyId, row.BranchId, row.ExamId, row.ExamVersion }).IsUnique();
        classification.Property(row => row.Nature).HasMaxLength(20);
        classification.Property(row => row.Procedure).HasMaxLength(150);
        classification.Property(row => row.Outcome).HasMaxLength(12);
        classification.HasOne<SstExam>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExamId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        classification.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var contact = model.Entity<SstExamContact>().ToTable("exame_contato");
        contact.HasIndex(row => new { row.CompanyId, row.BranchId, row.WorkerId }).IsUnique();
        contact.Property(row => row.ProtectedEmail).HasColumnType("text");
        contact.Property(row => row.Version).IsConcurrencyToken();
        contact.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var notice = model.Entity<SstExamNotice>().ToTable("exame_convocacao");
        notice.HasIndex(row => new { row.CompanyId, row.BranchId, row.ExamId, row.OperationId }).IsUnique();
        notice.HasIndex(row => new { row.CompanyId, row.BranchId, row.ExamId, row.Created });
        notice.HasIndex(row => row.JobId).IsUnique();
        notice.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        notice.Property(row => row.Time).HasConversion(time => time.ToTimeSpan(), value => TimeOnly.FromTimeSpan(value)).HasColumnType("time");
        notice.Property(row => row.Place).HasMaxLength(250);
        notice.HasOne<SstExam>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExamId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        notice.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        notice.HasOne<QueuedJob>().WithMany().HasForeignKey(row => row.JobId).OnDelete(DeleteBehavior.Restrict);
    }
}
