using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalReminderModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        model.Entity<IssuedStageDocument>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasName(db.Table("locacao_emissao_ordem_uk"));
        var file = model.Entity<RentalClientDocument>();
        file.ToTable("documento_locacao").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id });
        file.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("documento_locacao_numero_unico"));
        file.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        file.Property(row => row.Title).HasMaxLength(150);
        file.Property(row => row.Kind).HasMaxLength(40);
        file.Property(row => row.Name).HasMaxLength(120);
        file.Property(row => row.Media).HasMaxLength(40);
        file.Property(row => row.Content).HasColumnType("mediumblob");
        file.Property(row => row.Submission).HasMaxLength(64);
        file.Property(row => row.Version).IsConcurrencyToken();
        file.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Created });
        file.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        file.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        file.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var reminder = model.Entity<RentalReminder>();
        reminder.ToTable("lembrete_locacao").HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("lembrete_locacao_numero_unico"));
        reminder.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        reminder.Property(row => row.Subject).HasMaxLength(150);
        reminder.Property(row => row.Note).HasMaxLength(1500);
        reminder.Property(row => row.Channel).HasMaxLength(20);
        reminder.Property(row => row.Recipient).HasMaxLength(254);
        reminder.Property(row => row.Submission).HasMaxLength(64);
        reminder.Property(row => row.Version).IsConcurrencyToken();
        reminder.Property(row => row.AutomaticOn).HasConversion(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
            stored => stored.HasValue ? DateOnly.FromDateTime(stored.Value) : (DateOnly?)null).HasColumnType("date");
        var schedule = model.Entity<RentalDailyReminderSettings>().ToTable("aviso_diario_locacao");
        schedule.HasKey(row => new { row.CompanyId, row.BranchId });
        schedule.Property(row => row.Channel).HasMaxLength(20);
        schedule.Property(row => row.LastResult).HasMaxLength(200);
        schedule.Property(row => row.LastDay).HasConversion(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
            stored => stored.HasValue ? DateOnly.FromDateTime(stored.Value) : (DateOnly?)null).HasColumnType("date");
        schedule.Property(row => row.Version).IsConcurrencyToken();
        schedule.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        schedule.HasOne<Account>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
        reminder.HasIndex(row => new { row.CompanyId, row.BranchId, row.Due });
        reminder.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        reminder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        reminder.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        reminder.HasOne<RentalClientDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.AttachmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        reminder.HasOne<IssuedStageDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.IssuedId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("lem_emissao_fk"));
        reminder.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
