using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstPcmsoModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var program = model.Entity<SstPcmsoProgram>().ToTable("pcmso_programa");
        program.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        program.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        program.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        program.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Active });
        program.Property(row => row.Title).HasMaxLength(150);
        program.Property(row => row.LegalRepresentative).HasMaxLength(150);
        program.Property(row => row.RevisionNote).HasMaxLength(1000);
        program.Property(row => row.Remarks).HasColumnType("text");
        program.Property(row => row.Protocols).HasColumnType("text");
        program.Property(row => row.Model).HasMaxLength(30);
        program.Property(row => row.GroupColor).HasMaxLength(7);
        program.Property(row => row.ExamColor).HasMaxLength(7);
        program.Property(row => row.CoverName).HasMaxLength(160);
        program.Property(row => row.CoverJpeg).HasColumnType("mediumblob");
        program.Property(row => row.StartsOn).HasColumnType("date").HasConversion(date);
        program.Property(row => row.EndsOn).HasColumnType("date").HasConversion(date);
        program.Property(row => row.Version).IsConcurrencyToken();
        program.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        program.HasOne<SstRole>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.RoleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        program.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        program.HasOne<SstProfessional>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DoctorId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SstPcmsoRevision>().ToTable("pcmso_revisao");
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.Number }).IsUnique();
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.SourceVersion }).IsUnique();
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.OperationId }).IsUnique();
        revision.Property(row => row.Doctor).HasMaxLength(150);
        revision.Property(row => row.Scope).HasMaxLength(180);
        revision.Property(row => row.Title).HasMaxLength(150);
        revision.Property(row => row.RevisionNote).HasMaxLength(1000);
        revision.Property(row => row.Protocols).HasColumnType("text");
        revision.Property(row => row.Author).HasMaxLength(150);
        revision.Property(row => row.StartsOn).HasColumnType("date").HasConversion(date);
        revision.Property(row => row.EndsOn).HasColumnType("date").HasConversion(date);
        revision.Property(row => row.Content).HasColumnType("mediumblob");
        revision.Property(row => row.WordContent).HasColumnType("mediumblob");
        revision.Property(row => row.SourceFingerprint).HasMaxLength(64);
        revision.HasOne<SstPcmsoProgram>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProgramId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<SstProfessional>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DoctorId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var notice = model.Entity<SstPcmsoNoticeSetting>().ToTable("pcmso_convocacao_config");
        notice.HasKey(row => row.EstablishmentId);
        notice.Property(row => row.EstablishmentId).ValueGeneratedNever();
        notice.Property(row => row.Time).HasConversion(time => time.HasValue ? time.Value.ToTimeSpan() : (TimeSpan?)null,
            value => value.HasValue ? TimeOnly.FromTimeSpan(value.Value) : null).HasColumnType("time");
        notice.Property(row => row.Place).HasMaxLength(250);
        notice.Property(row => row.ProtectedEmployerEmail).HasMaxLength(900);
        notice.Property(row => row.Version).IsConcurrencyToken();
        notice.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var employerNotice = model.Entity<SstPcmsoEmployerNotice>().ToTable("pcmso_empregador_aviso");
        employerNotice.HasIndex(row => row.JobId).IsUnique();
        employerNotice.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Created });
        employerNotice.Property(row => row.Exams).HasColumnType("json");
        employerNotice.Property(row => row.Place).HasMaxLength(250);
        employerNotice.Property(row => row.Day).HasColumnType("date").HasConversion(date);
        employerNotice.Property(row => row.Time).HasConversion(time => time.ToTimeSpan(), value => TimeOnly.FromTimeSpan(value)).HasColumnType("time");
        employerNotice.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        employerNotice.HasOne<QueuedJob>().WithMany().HasForeignKey(row => row.JobId).OnDelete(DeleteBehavior.Restrict);
        employerNotice.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        var source = model.Entity<SstPcmsoExam>().ToTable("pcmso_exame");
        source.HasIndex(row => new { row.CompanyId, row.BranchId, row.ExamId }).IsUnique();
        source.HasIndex(row => new { row.CompanyId, row.BranchId, row.RevisionId, row.Protocol, row.ScheduledFor });
        source.Property(row => row.ScheduledFor).HasColumnType("date").HasConversion(date);
        source.HasOne<SstExam>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExamId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        source.HasOne<SstPcmsoRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var cat = model.Entity<SstPcmsoCat>().ToTable("pcmso_cat");
        cat.HasIndex(row => new { row.CompanyId, row.Receipt }).IsUnique();
        cat.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        cat.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        cat.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Active, row.IssuedOn });
        cat.Property(row => row.Receipt).HasMaxLength(23);
        cat.Property(row => row.InitialReceipt).HasMaxLength(23);
        cat.Property(row => row.Communication).HasMaxLength(24);
        cat.Property(row => row.Occurrence).HasMaxLength(16);
        cat.Property(row => row.DiseaseCode).HasMaxLength(4);
        cat.Property(row => row.IssuedOn).HasColumnType("date").HasConversion(date);
        cat.Property(row => row.Version).IsConcurrencyToken();
        cat.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        cat.HasOne<SstRole>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.RoleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        cat.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var nullableDate = new ValueConverter<DateOnly?, DateTime?>(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null);
        var followup = model.Entity<SstPcmsoFollowup>().ToTable("pcmso_acompanhamento");
        followup.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        followup.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        followup.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.WorkerId, row.Active, row.From });
        followup.Property(row => row.From).HasColumnType("date").HasConversion(date);
        followup.Property(row => row.Through).HasColumnType("date").HasConversion(nullableDate);
        followup.Property(row => row.Version).IsConcurrencyToken();
        followup.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        followup.HasOne<SstRole>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.RoleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        followup.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var disease = model.Entity<SstPcmsoDisease>().ToTable("pcmso_doenca");
        disease.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        disease.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        disease.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.WorkerId, row.Active, row.ConfirmedOn });
        disease.Property(row => row.ConfirmedOn).HasColumnType("date").HasConversion(date);
        disease.Property(row => row.EndedOn).HasColumnType("date").HasConversion(nullableDate);
        disease.Property(row => row.Cid).HasMaxLength(4);
        disease.Property(row => row.Version).IsConcurrencyToken();
        disease.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var issue = model.Entity<SstPcmsoAnnualIssue>().ToTable("pcmso_relatorio_emitido");
        issue.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.Id });
        issue.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.Number }).IsUnique().HasDatabaseName("IX_sst_pcmso_emissao_numero");
        issue.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.OperationId }).IsUnique().HasDatabaseName("IX_sst_pcmso_emissao_operacao");
        issue.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.To, row.From }).HasDatabaseName("IX_sst_pcmso_emissao_periodo");
        issue.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.PreviousId }).HasDatabaseName("IX_sst_pcmso_emissao_anterior");
        issue.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.SupersedesId }).HasDatabaseName("IX_sst_pcmso_emissao_corrigida");
        issue.Property(row => row.From).HasColumnType("date").HasConversion(date);
        issue.Property(row => row.To).HasColumnType("date").HasConversion(date);
        issue.Property(row => row.Author).HasMaxLength(150);
        issue.Property(row => row.Credential).HasMaxLength(80);
        issue.Property(row => row.Fingerprint).HasMaxLength(64);
        issue.Property(row => row.Snapshot).HasColumnType("mediumtext");
        issue.Property(row => row.Pdf).HasColumnType("mediumblob");
        issue.Property(row => row.Word).HasColumnType("mediumblob");
        issue.HasOne<SstPcmsoProgram>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProgramId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        issue.HasOne<SstPcmsoRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProgramRevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        issue.HasOne<SstPcmsoAnnualIssue>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ProgramId, Id = row.PreviousId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_sst_pcmso_emissao_anterior");
        issue.HasOne<SstPcmsoAnnualIssue>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ProgramId, Id = row.SupersedesId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ProgramId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_sst_pcmso_emissao_corrigida");
        issue.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
