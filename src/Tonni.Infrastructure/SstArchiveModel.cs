using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstArchiveModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var document = model.Entity<SstArchiveDocument>().ToTable("arquivo_digital", table =>
        {
            table.HasCheckConstraint(db.Table("arquivo_escopo_ck"), "worker_id IS NULL OR establishment_id IS NOT NULL");
            table.HasCheckConstraint(db.Table("arquivo_cipa_ck"), "cipa_cycle_id IS NULL OR (establishment_id IS NOT NULL AND worker_id IS NULL)");
            table.HasCheckConstraint(db.Table("arquivo_terceiro_ck"),
                "third_party_id IS NULL OR (establishment_id IS NULL AND worker_id IS NULL AND cipa_cycle_id IS NULL)");
        });
        document.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        document.HasAlternateKey(row => row.SequenceNumber);
        document.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        document.Property(row => row.Version).IsConcurrencyToken();
        document.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active, row.ClientUnitId });
        document.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        document.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        document.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        document.HasOne<SstCipaCycle>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.CipaCycleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id })
            .HasConstraintName(db.Table("arquivo_cipa_fk")).OnDelete(DeleteBehavior.Restrict);
        document.HasOne<SstThirdParty>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.ThirdPartyId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id })
            .HasConstraintName(db.Table("arquivo_terceiro_fk")).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SstArchiveRevision>().ToTable("arquivo_digital_revisao", table =>
            table.HasCheckConstraint(db.Table("arquivo_digital_vigencia_ck"), "starts_on IS NULL OR ends_on IS NULL OR starts_on <= ends_on"));
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        revision.HasIndex(row => new { row.DocumentId, row.Number }).IsUnique();
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.ActorId, row.OperationId }).IsUnique();
        revision.Property(row => row.RequestHash).HasMaxLength(64);
        revision.Property(row => row.Title).HasMaxLength(150);
        revision.Property(row => row.Category).HasMaxLength(30);
        revision.Property(row => row.Name).HasMaxLength(120);
        revision.Property(row => row.MediaType).HasMaxLength(40);
        revision.Property(row => row.ObjectKey).HasMaxLength(180);
        revision.Property(row => row.FileHash).HasMaxLength(64);
        revision.Property(row => row.Author).HasMaxLength(150);
        revision.Property(row => row.StartsOn).HasConversion(date).HasColumnType("date");
        revision.Property(row => row.EndsOn).HasConversion(date).HasColumnType("date");
        revision.HasOne<SstArchiveDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var rule = model.Entity<SstArchiveRule>().ToTable("arquivo_digital_regra");
        rule.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        rule.HasAlternateKey(row => row.SequenceNumber);
        rule.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        rule.HasIndex(row => new { row.CompanyId, row.BranchId, row.EmployerId, row.Category, row.Scope }).IsUnique();
        rule.Property(row => row.Name).HasMaxLength(150);
        rule.Property(row => row.Category).HasMaxLength(30);
        rule.Property(row => row.Scope).HasMaxLength(30);
        rule.Property(row => row.Version).IsConcurrencyToken();
        rule.Property(row => row.RecurrenceStart).HasConversion(date).HasColumnType("date");
        rule.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EmployerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var applied = model.Entity<SstArchiveAppliedRule>().ToTable("arquivo_digital_regra_aplicada");
        applied.HasKey(row => row.RevisionId);
        applied.Property(row => row.RuleName).HasMaxLength(150);
        applied.Property(row => row.Reviewer).HasMaxLength(150);
        applied.Property(row => row.Reason).HasMaxLength(500);
        applied.Property(row => row.AttachBy).HasConversion(date).HasColumnType("date");
        applied.Property(row => row.RenewOn).HasConversion(date).HasColumnType("date");
        applied.Property(row => row.WarnOn).HasConversion(date).HasColumnType("date");
        applied.HasOne<SstArchiveRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        applied.HasOne<SstArchiveRule>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RuleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var recipient = model.Entity<SstArchiveRuleRecipient>().ToTable("arquivo_digital_destinatario");
        recipient.HasKey(row => new { row.RuleId, row.AccountId });
        recipient.HasOne<SstArchiveRule>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RuleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        recipient.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);

        var mail = model.Entity<SstArchiveMail>().ToTable("arquivo_digital_email");
        mail.HasIndex(row => new { row.RevisionId, row.AccountId, row.Kind }).IsUnique();
        mail.Property(row => row.Kind).HasMaxLength(20);
        mail.Property(row => row.Due).HasConversion(date).HasColumnType("date");
        mail.HasOne<SstArchiveRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        mail.HasOne<QueuedJob>().WithMany().HasForeignKey(row => row.Id).OnDelete(DeleteBehavior.Restrict);
        mail.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
