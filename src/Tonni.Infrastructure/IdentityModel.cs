using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

public static class IdentityModel
{
    public static IReadOnlyList<string> Tables { get; } = ["credencial", "sessao", "codigo_acesso", "limite_acesso", "auditoria_acesso", "fila_acesso"];
    public static bool ScopesMailByCompany(string slug) => slug == "energia-solar";

    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var credential = model.Entity<Credential>().ToTable("credencial");
        credential.HasKey(row => row.AccountId);
        credential.HasOne<Account>().WithOne().HasForeignKey<Credential>(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        credential.Property(row => row.Login).HasMaxLength(254).UseCollation("utf8mb4_bin");
        credential.Property(row => row.Email).HasMaxLength(254).UseCollation("utf8mb4_bin");
        credential.Property(row => row.PasswordHash).HasMaxLength(512);
        credential.Property(row => row.Totp).HasMaxLength(512);
        credential.HasIndex(row => row.Login).IsUnique();
        credential.HasIndex(row => row.Email).IsUnique();

        var session = model.Entity<LoginSession>().ToTable("sessao");
        session.HasOne<Credential>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        session.HasIndex(row => row.Expires);
        session.HasIndex(row => row.AccountId);
        session.Property(row => row.Device).HasMaxLength(80);

        var preferences = model.Entity<AccountPreference>().ToTable("preferencia_usuario");
        preferences.HasKey(row => row.AccountId);
        preferences.HasOne<Account>().WithOne().HasForeignKey<AccountPreference>(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        preferences.HasOne<Branch>().WithMany().HasForeignKey(row => row.PreferredBranchId).OnDelete(DeleteBehavior.Restrict);
        preferences.Property(row => row.Phone).HasMaxLength(20);
        preferences.Property(row => row.Version).IsConcurrencyToken();

        var notices = model.Entity<NoticeRead>().ToTable("aviso_leitura");
        notices.HasKey(row => new { row.AccountId, row.CompanyId, row.BranchId, row.Kind, row.SourceId });
        notices.Property(row => row.Kind).HasMaxLength(24);
        notices.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        notices.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var token = model.Entity<IdentityToken>().ToTable("codigo_acesso");
        token.HasKey(row => row.Hash);
        token.Property(row => row.Hash).HasMaxLength(64).UseCollation("utf8mb4_bin");
        token.Property(row => row.Purpose).HasMaxLength(24);
        token.Property(row => row.ProtectedData).HasMaxLength(1024);
        token.HasOne<Credential>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        token.HasIndex(row => new { row.AccountId, row.Purpose });
        token.HasIndex(row => row.Expires);

        var limit = model.Entity<LoginLimit>().ToTable("limite_acesso");
        limit.HasKey(row => row.Key);
        limit.Property(row => row.Key).HasMaxLength(64).UseCollation("utf8mb4_bin");
        limit.HasIndex(row => row.Until);

        var audit = model.Entity<IdentityAudit>().ToTable("auditoria_acesso");
        audit.Property(row => row.Action).HasMaxLength(30);
        audit.Property(row => row.Result).HasMaxLength(30);
        audit.HasIndex(row => new { row.AccountId, row.Created });

        var mail = model.Entity<IdentityMail>().ToTable("fila_acesso");
        if (ScopesMailByCompany(db.ProductSlug))
            mail.HasOne<Company>().WithMany().HasForeignKey(row => row.CompanyId)
                .HasConstraintName(db.Table("fila_acesso_empresa_fk")).OnDelete(DeleteBehavior.Restrict);
        else mail.Ignore(row => row.CompanyId);
        mail.Property(row => row.LastError).HasMaxLength(80);
        mail.HasIndex(row => new { row.Done, row.Failed, row.Available });
    }
}
