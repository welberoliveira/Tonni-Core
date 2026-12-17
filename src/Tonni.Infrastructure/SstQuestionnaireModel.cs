using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstQuestionnaireModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var survey = model.Entity<SstQuestionnaire>().ToTable("psicossocial_questionario");
        survey.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        survey.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        survey.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        survey.HasOne<SstErgonomicAssessment>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, Id = row.AssessmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        survey.Property(row => row.Title).HasMaxLength(150);
        survey.Property(row => row.Questions).HasColumnType("json");
        survey.Property(row => row.Counts).HasColumnType("json");
        survey.Property(row => row.Weights).HasColumnType("json");
        survey.Property(row => row.QuestionRules).HasColumnType("json");
        survey.Property(row => row.Deadline).HasConversion(date).HasColumnType("date");
        survey.Property(row => row.Status).HasMaxLength(20);
        survey.Property(row => row.Version).IsConcurrencyToken();

        var pass = model.Entity<SstQuestionnairePass>().ToTable("psicossocial_codigo");
        pass.HasIndex(row => new { row.QuestionnaireId, row.TokenHash }).IsUnique();
        pass.HasIndex(row => new { row.CompanyId, row.BranchId, row.QuestionnaireId, row.Batch });
        pass.Property(row => row.TokenHash).HasMaxLength(64).IsFixedLength();
        pass.Property(row => row.ProtectedCode).HasMaxLength(500);
        pass.HasOne<SstQuestionnaire>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.QuestionnaireId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var text = model.Entity<SstQuestionnaireText>().ToTable("psicossocial_resposta_texto", table =>
        {
            table.HasCheckConstraint("sst_psicossocial_texto_posicao_ck", "`position` BETWEEN 0 AND 19");
            table.HasCheckConstraint("sst_psicossocial_texto_revisao_ck",
                "(`weight` IS NULL AND `reviewed_at` IS NULL) OR (`weight` IS NOT NULL AND `weight` BETWEEN -10 AND 10 AND `reviewed_at` IS NOT NULL)");
        });
        text.HasOne<SstQuestionnaire>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.QuestionnaireId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        text.HasIndex(row => new { row.CompanyId, row.BranchId, row.QuestionnaireId, row.Position, row.Weight });
        text.Property(row => row.ProtectedText).HasColumnType("text");
        text.Property(row => row.Version).IsConcurrencyToken();
    }
}
