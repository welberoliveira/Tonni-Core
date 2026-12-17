using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstComplaintModel
{
    internal static void Configure(ModelBuilder model)
    {
        var channel = model.Entity<SstComplaintChannel>().ToTable("denuncia_canal");
        channel.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        channel.HasIndex(row => new { row.CompanyId, row.BranchId }).IsUnique();
        channel.Property(row => row.Name).HasMaxLength(150);
        channel.Property(row => row.Version).IsConcurrencyToken();
        channel.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var reviewer = model.Entity<SstComplaintReviewer>().ToTable("denuncia_responsavel");
        reviewer.HasKey(row => new { row.ChannelId, row.AccountId });
        reviewer.HasOne<SstComplaintChannel>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ChannelId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        reviewer.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);

        var complaint = model.Entity<SstComplaint>().ToTable("denuncia");
        complaint.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        complaint.HasIndex(row => new { row.ChannelId, row.Number }).IsUnique();
        complaint.HasIndex(row => new { row.ChannelId, row.TrackingHash }).IsUnique();
        complaint.HasIndex(row => new { row.ChannelId, row.OperationId }).IsUnique();
        complaint.HasIndex(row => new { row.CompanyId, row.BranchId, row.Status, row.Received });
        complaint.Property(row => row.Category).HasMaxLength(40);
        complaint.Property(row => row.Status).HasMaxLength(32);
        complaint.Property(row => row.TrackingHash).HasMaxLength(64);
        complaint.Property(row => row.ProtectedStatement).HasColumnType("mediumtext");
        complaint.Property(row => row.Version).IsConcurrencyToken();
        complaint.HasOne<SstComplaintChannel>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ChannelId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        complaint.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var history = model.Entity<SstComplaintEvent>().ToTable("denuncia_historico");
        history.HasIndex(row => new { row.ComplaintId, row.OperationId }).IsUnique();
        history.HasIndex(row => new { row.ComplaintId, row.Version }).IsUnique();
        history.Property(row => row.Actor).HasMaxLength(150);
        history.Property(row => row.Action).HasMaxLength(60);
        history.Property(row => row.ProtectedNote).HasColumnType("mediumtext");
        history.HasOne<SstComplaint>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ComplaintId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        var evidence = model.Entity<SstComplaintEvidence>().ToTable("denuncia_evidencia");
        evidence.Property(row => row.Media).HasMaxLength(90);
        evidence.Property(row => row.Extension).HasMaxLength(10);
        evidence.Property(row => row.ProtectedContent).HasColumnType("longblob");
        evidence.HasOne<SstComplaint>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ComplaintId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
