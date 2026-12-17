using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Worker;

internal static class IdentityProvision
{
    private sealed record LegacyUser(string Issuer, string Subject, string Login, string? Email, bool EmailVerified, bool Support);

    public static async Task DemoAsync(TonniDb db, Product product, CancellationToken ct)
    {
        var admin = Need("TONNI_DEMO_ADMIN_PASSWORD");
        var team = Need("TONNI_DEMO_TEAM_PASSWORD");
        var legacy = "http://localhost:5188/realms/" + product.Slug;
        var current = "tonni-local:" + product.Slug;
        var updated = 0;
        var users = product.Slug == "sst" ? new[] { "admin", "tecnico", "suporte", "clinico" } : ["admin", "tecnico", "suporte"];
        foreach (var login in users)
        {
            var subject = Guid.ParseExact(IdentitySecurity.Hash("tonni-demo/" + product.Slug + "/" + login)[..32], "N").ToString();
            var email = login + "@tonni.test";
            var account = await db.Accounts.IgnoreQueryFilters().SingleOrDefaultAsync(row => (row.Issuer == legacy || row.Issuer == current)
                && row.Subject == subject && row.Email == email && row.Active, ct);
            if (account is null || await db.Credentials.AnyAsync(row => row.AccountId == account.Id, ct)) continue;
            db.Credentials.Add(new Credential { AccountId = account.Id, Login = login, Email = email, EmailVerified = true,
                PasswordHash = IdentitySecurity.HashPassword(login == "admin" ? admin : team), Support = login == "suporte" });
            updated++;
        }
        await db.SaveChangesAsync(ct);
        Console.WriteLine($"{product.Slug} · {updated} credenciais fictícias criadas");
    }

    public static async Task ImportAsync(TonniDb db, Product product, CancellationToken ct)
    {
        var source = new Uri(Need("TONNI_LEGACY_ISSUER"), UriKind.Absolute);
        if (!source.AbsolutePath.TrimEnd('/').EndsWith("/realms/" + product.Slug, StringComparison.Ordinal))
            throw new InvalidOperationException("Emissor de origem incompatível com o segmento.");
        var entries = JsonSerializer.Deserialize<LegacyUser[]>(await File.ReadAllTextAsync(Need("TONNI_IDENTITY_MANIFEST"), ct),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
        var selected = entries.Where(row => row.Issuer == source.AbsoluteUri.TrimEnd('/')).ToArray();
        if (selected.Length == 0) throw new InvalidOperationException("O manifesto não contém identidades deste emissor.");
        var emails = selected.Where(row => row.EmailVerified && !string.IsNullOrWhiteSpace(row.Email))
            .GroupBy(row => row.Email!.Trim().ToLowerInvariant()).ToDictionary(group => group.Key, group => group.Count());
        var logins = selected.GroupBy(row => row.Login?.Trim().ToLowerInvariant() ?? "").ToDictionary(group => group.Key, group => group.Count());
        var subjects = selected.GroupBy(row => row.Subject).ToDictionary(group => group.Key, group => group.Count());
        var imported = 0;
        var existing = 0;
        var pending = 0;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var row in selected)
        {
            var login = row.Login?.Trim().ToLowerInvariant() ?? "";
            var email = row.Email?.Trim().ToLowerInvariant();
            var account = await db.Accounts.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Issuer == row.Issuer
                && item.Subject == row.Subject && item.Active, ct);
            if (account is not null && await db.Credentials.AnyAsync(item => item.AccountId == account.Id, ct)) { existing++; continue; }
            if (account is null || login.Length is < 3 or > 100 || !login.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_')
                || logins[login] != 1 || subjects[row.Subject] != 1 || !row.EmailVerified || email is null || email.Length > 254
                || !System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email
                || emails.GetValueOrDefault(email) != 1 || (account.Email.Length > 0 && !string.Equals(account.Email, email, StringComparison.OrdinalIgnoreCase))
                || await db.Credentials.AnyAsync(item => item.Login == login || item.Email == email, ct))
            {
                pending++;
                continue;
            }
            db.Credentials.Add(new Credential { AccountId = account.Id, Login = login, Email = email, EmailVerified = true, Support = row.Support });
            imported++;
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        Console.WriteLine($"{product.Slug} · {imported} aguardam definição de senha, {existing} já existiam, {pending} exigem revisão");
    }

    public static async Task ReportAsync(TonniDb db, Product product, CancellationToken ct)
    {
        var accounts = await db.Accounts.IgnoreQueryFilters().CountAsync(row => row.Active, ct);
        var credentials = await db.Credentials.CountAsync(row => row.PasswordHash != null, ct);
        var awaiting = await db.Credentials.CountAsync(row => row.PasswordHash == null, ct);
        var administrators = await (from membership in db.Memberships.IgnoreQueryFilters()
            join credential in db.Credentials on membership.AccountId equals credential.AccountId
            join account in db.Accounts.IgnoreQueryFilters() on credential.AccountId equals account.Id
            where membership.Active && membership.Role == Roles.Administrator && account.Active && credential.PasswordHash != null
            select membership.CompanyId).Distinct().CountAsync(ct);
        var companies = await db.Companies.IgnoreQueryFilters().CountAsync(ct);
        Console.WriteLine($"{product.Slug} · contas ativas={accounts}, credenciais prontas={credentials}, aguardando senha={awaiting}, empresas com administrador={administrators}/{companies}");
    }

    private static string Need(string key) => Environment.GetEnvironmentVariable(key)
        ?? throw new InvalidOperationException("Configure " + key + ".");
}
