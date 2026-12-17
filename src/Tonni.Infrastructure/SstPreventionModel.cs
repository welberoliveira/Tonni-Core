using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstPreventionModel
{
    internal const string ActionOriginRule = "(risk_id IS NOT NULL AND group_id IS NOT NULL AND inspection_id IS NULL AND accident_id IS NULL) OR (risk_id IS NULL AND inspection_id IS NOT NULL AND accident_id IS NULL) OR (risk_id IS NULL AND inspection_id IS NULL AND accident_id IS NOT NULL)";

    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var matrix = model.Entity<SstRiskMatrix>().ToTable("matriz_risco");
        matrix.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        matrix.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        matrix.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        matrix.Property(row => row.Name).HasMaxLength(100);
        matrix.Property(row => row.Version).IsConcurrencyToken();
        matrix.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var matrixRevision = model.Entity<SstRiskMatrixRevision>().ToTable("matriz_risco_revisao");
        matrixRevision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        matrixRevision.HasIndex(row => new { row.MatrixId, row.Revision }).IsUnique();
        matrixRevision.Property(row => row.Name).HasMaxLength(100);
        matrixRevision.Property(row => row.Cells).HasMaxLength(9).IsUnicode(false);
        matrixRevision.HasOne<SstRiskMatrix>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.MatrixId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var risk = model.Entity<SstRisk>().ToTable("risco_ocupacional");
        risk.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, row.Id });
        risk.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        risk.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        risk.Property(row => row.Hazard).HasMaxLength(150);
        risk.Property(row => row.Category).HasMaxLength(25);
        risk.Property(row => row.Exposure).HasMaxLength(1000);
        risk.Property(row => row.Control).HasMaxLength(1500);
        risk.Property(row => row.Monitoring).HasMaxLength(15);
        risk.Property(row => row.RiskPriority).HasColumnType("tinyint unsigned");
        risk.Property(row => row.Version).IsConcurrencyToken();
        risk.HasOne<SstRiskMatrixRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.MatrixRevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("risco_matriz_revisao_fk"));
        risk.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var action = model.Entity<SstPreventionAction>().ToTable("acao_preventiva", table =>
            table.HasCheckConstraint(db.Table("acao_origem_v17_ck"), ActionOriginRule));
        action.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        action.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        action.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        action.Property(row => row.Title).HasMaxLength(150);
        action.Property(row => row.ResponsibleName).HasMaxLength(150);
        action.Property(row => row.DueOn).HasConversion(day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date)).HasColumnType("date");
        action.Property(row => row.Priority).HasMaxLength(15);
        action.Property(row => row.Measure).HasMaxLength(1500);
        action.Property(row => row.Status).HasMaxLength(20);
        action.Property(row => row.Version).IsConcurrencyToken();
        action.HasOne<SstRisk>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, Id = row.RiskId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("acao_risco_fk"));
        action.HasOne<SstInspection>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.InspectionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("acao_inspecao_fk"));
        action.HasOne<SstAccident>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.AccidentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("acao_acidente_fk"));

        var evidence = model.Entity<SstActionEvidence>().ToTable("evidencia_acao_preventiva");
        evidence.HasIndex(row => new { row.ActionId, row.OperationId }).IsUnique();
        evidence.Property(row => row.Name).HasMaxLength(120);
        evidence.Property(row => row.MediaType).HasMaxLength(80);
        evidence.Property(row => row.ObjectKey).HasMaxLength(180);
        evidence.Property(row => row.Author).HasMaxLength(150);
        evidence.HasOne<SstPreventionAction>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ActionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var program = model.Entity<SstRiskProgram>().ToTable("programa_risco");
        program.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        program.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        program.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        program.Property(row => row.Responsible).HasMaxLength(250);
        program.Property(row => row.RevisionNote).HasMaxLength(1000);
        program.Property(row => row.LegalRepresentative).HasMaxLength(150);
        program.Property(row => row.EnvironmentColor).HasMaxLength(7);
        program.Property(row => row.ActionColor).HasMaxLength(7);
        program.Property(row => row.CoverName).HasMaxLength(160);
        program.Property(row => row.CoverJpeg).HasColumnType("mediumblob");
        var optionalDay = new ValueConverter<DateOnly?, DateTime?>(
            day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : null,
            date => date.HasValue ? DateOnly.FromDateTime(date.Value) : null);
        program.Property(row => row.ReferenceDay).HasConversion(optionalDay).HasColumnType("date");
        program.Property(row => row.ValidUntil).HasConversion(optionalDay).HasColumnType("date");
        program.Property(row => row.RiskAssessmentOn).HasConversion(optionalDay).HasColumnType("date");
        program.Property(row => row.ManagementCertificateUntil).HasConversion(optionalDay).HasColumnType("date");
        program.Property(row => row.Version).IsConcurrencyToken();
        program.ToTable(table => table.HasCheckConstraint(db.Table("pgr_recorte_ck"), "group_id IS NULL OR external_environment_id IS NULL"));
        program.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict).HasConstraintName(db.Table("pgr_estabelecimento_fk"));
        program.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("pgr_grupo_fk"));
        program.HasOne<SstExternalEnvironment>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.ExternalEnvironmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("pgr_ambiente_externo_fk"));
        program.HasOne<DocumentRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.TemplateRevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict).HasConstraintName(db.Table("pgr_modelo_fk"));
        program.HasOne<SstProfessional>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProfessionalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict).HasConstraintName(db.Table("pgr_profissional_fk"));

        var revision = model.Entity<SstProgramRevision>().ToTable("programa_risco_revisao");
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.Id })
            .HasName(db.Table("pgr_rev_escopo_uk"));
        revision.HasIndex(row => new { row.ProgramId, row.Number }).IsUnique();
        revision.HasIndex(row => new { row.ProgramId, row.OperationId }).IsUnique();
        revision.Property(row => row.SourceHash).HasMaxLength(64);
        revision.Property(row => row.Author).HasMaxLength(150);
        revision.Property(row => row.WordContent).HasColumnType("mediumblob");
        revision.Property(row => row.RiskAssessmentOn).HasConversion(optionalDay).HasColumnType("date");
        revision.Property(row => row.RiskReviewDueOn).HasConversion(optionalDay).HasColumnType("date");
        revision.HasOne<SstRiskProgram>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProgramId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var occurrence = model.Entity<SstPgrReviewOccurrence>().ToTable("pgr_ocorrencia");
        occurrence.HasIndex(row => new { row.ProgramId, row.EventId }).IsUnique();
        occurrence.Property(row => row.Day).HasConversion(day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date)).HasColumnType("date");
        occurrence.Property(row => row.Source).HasMaxLength(12);
        occurrence.Property(row => row.Reason).HasMaxLength(100);
        occurrence.Property(row => row.Note).HasMaxLength(500);
        occurrence.Property(row => row.CancellationReason).HasMaxLength(500);
        occurrence.HasOne<SstRiskProgram>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProgramId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("pgr_ocorrencia_programa_fk"));
        occurrence.HasOne<SstProgramRevision>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("pgr_ocorrencia_revisao_fk"));
    }
}
