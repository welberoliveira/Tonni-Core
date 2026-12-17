using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstCipaModel
{
    private static readonly ValueConverter<DateOnly, DateTime> Day = new(date => date.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));

    internal static void Configure(ModelBuilder model)
    {
        var cycle = model.Entity<SstCipaCycle>().ToTable("cipa_ciclo");
        cycle.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        cycle.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        cycle.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        cycle.HasIndex(row => new { row.CompanyId, row.BranchId, row.OwnerId, row.OperationId }).IsUnique();
        cycle.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.ElectionDay });
        cycle.Property(row => row.Title).HasMaxLength(150);
        cycle.Property(row => row.Status).HasMaxLength(32);
        cycle.Property(row => row.Commission).HasMaxLength(500);
        cycle.Property(row => row.UnionNotice).HasMaxLength(160);
        cycle.Property(row => row.NoticeDay).HasConversion(Day).HasColumnType("date");
        cycle.Property(row => row.PreviousMandateEnd).HasConversion(Day).HasColumnType("date");
        cycle.Property(row => row.RegistrationStart).HasConversion(Day).HasColumnType("date");
        cycle.Property(row => row.RegistrationEnd).HasConversion(Day).HasColumnType("date");
        cycle.Property(row => row.ElectionDay).HasConversion(Day).HasColumnType("date");
        cycle.Property(row => row.MandateStart).HasConversion(Day).HasColumnType("date");
        cycle.Property(row => row.MandateEnd).HasConversion(Day).HasColumnType("date");
        cycle.Property(row => row.Version).IsConcurrencyToken();
        cycle.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        cycle.HasOne<Account>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);

        var candidate = model.Entity<SstCipaCandidate>().ToTable("cipa_inscricao");
        candidate.HasIndex(row => new { row.CycleId, row.WorkerId }).IsUnique();
        candidate.HasIndex(row => new { row.CycleId, row.Number }).IsUnique();
        candidate.HasIndex(row => new { row.CycleId, row.OperationId }).IsUnique();
        candidate.Property(row => row.Worker).HasMaxLength(150);
        candidate.Property(row => row.Registration).HasMaxLength(150);
        candidate.Property(row => row.RegisteredOn).HasConversion(Day).HasColumnType("date");
        candidate.Property(row => row.ServiceSince).HasConversion(Day).HasColumnType("date");
        candidate.HasOne<SstCipaCycle>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.CycleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        candidate.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var elector = model.Entity<SstCipaElector>().ToTable("cipa_eleitor");
        elector.HasIndex(row => new { row.CycleId, row.WorkerId }).IsUnique();
        elector.HasIndex(row => new { row.CycleId, row.TokenHash }).IsUnique();
        elector.Property(row => row.TokenHash).HasMaxLength(64);
        elector.Property(row => row.Worker).HasMaxLength(150);
        elector.Property(row => row.Registration).HasMaxLength(150);
        elector.HasOne<SstCipaCycle>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.CycleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        elector.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var ballot = model.Entity<SstCipaBallot>().ToTable("cipa_voto");
        AttachCycle(ballot, ballot.Property(row => row.CycleId));
        ballot.Property(row => row.ProtectedChoice).HasMaxLength(350);

        var history = model.Entity<SstCipaHistory>().ToTable("cipa_historico");
        AttachCycle(history, history.Property(row => row.CycleId));
        history.HasIndex(row => new { row.CycleId, row.OperationId }).IsUnique();
        history.Property(row => row.Action).HasMaxLength(50);
        history.Property(row => row.Actor).HasMaxLength(150);
        history.Property(row => row.Snapshot).HasColumnType("json");

        var file = model.Entity<SstCipaFile>().ToTable("cipa_arquivo");
        AttachCycle(file, file.Property(row => row.CycleId));
        file.HasIndex(row => new { row.CycleId, row.OperationId }).IsUnique();
        file.Property(row => row.Kind).HasMaxLength(45);
        file.Property(row => row.Name).HasMaxLength(120);
        file.Property(row => row.Media).HasMaxLength(80);
        file.Property(row => row.ObjectKey).HasMaxLength(180);
        file.Property(row => row.Actor).HasMaxLength(150);
    }

    private static void AttachCycle<TEntity>(EntityTypeBuilder<TEntity> row, PropertyBuilder<Guid> cycleId) where TEntity : class, IBranchRecord =>
        row.HasOne<SstCipaCycle>().WithMany().HasForeignKey(nameof(IBranchRecord.CompanyId), nameof(IBranchRecord.BranchId), cycleId.Metadata.Name)
            .HasPrincipalKey(cycle => new { cycle.CompanyId, cycle.BranchId, cycle.Id }).OnDelete(DeleteBehavior.Restrict);
}
