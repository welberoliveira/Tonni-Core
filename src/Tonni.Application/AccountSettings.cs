using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record AccountProfileView(string Name, string Email, bool EmailVerified, string? Phone, Guid? PreferredBranchId, int Version);
public sealed record AccountProfileInput(string? Name, string? Phone, Guid? PreferredBranchId, int Version);

public sealed class AccountSettings(TonniDb db, Access access)
{
    public async Task<AccountProfileView> ReadAsync(CancellationToken ct)
    {
        var user = access.User;
        var email = await db.Credentials.AsNoTracking().Where(row => row.AccountId == user.Id)
            .Select(row => new { row.Email, row.EmailVerified }).SingleAsync(ct);
        var preferences = await db.AccountPreferences.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == user.Id, ct);
        return new(user.Name, email.Email ?? "", email.EmailVerified, preferences?.Phone, preferences?.PreferredBranchId, preferences?.Version ?? 0);
    }

    public async Task SaveAsync(AccountProfileInput input, CancellationToken ct)
    {
        var id = access.User.Id;
        var name = CompanyService.Text(input.Name, "Nome de exibição", 150);
        var phone = Phone(input.Phone);
        if (input.PreferredBranchId is Guid branch && !access.Units.Any(unit => unit.Active && unit.BranchId == branch))
            throw new InvalidData("Escolha uma unidade à qual sua conta tenha acesso.");
        var user = await db.Accounts.SingleAsync(row => row.Id == id, ct);
        var preferences = await db.AccountPreferences.SingleOrDefaultAsync(row => row.AccountId == id, ct);
        if (input.Version != (preferences?.Version ?? 0)) throw new ConcurrentEdit();
        if (preferences is null)
        {
            preferences = new() { AccountId = id };
            db.AccountPreferences.Add(preferences);
        }
        else preferences.Version++;
        user.Name = name;
        preferences.Phone = phone;
        preferences.PreferredBranchId = input.PreferredBranchId;
        db.IdentityAudits.Add(new IdentityAudit { AccountId = id, Action = "perfil.editar", Result = "permitida", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
    }

    private static string? Phone(string? value)
    {
        var input = value?.Trim();
        if (string.IsNullOrEmpty(input)) return null;
        if (input.Length > 32 || input.Skip(input.StartsWith('+') ? 1 : 0).Any(ch => !char.IsAsciiDigit(ch) && ch is not (' ' or '(' or ')' or '-' or '.')))
            throw new InvalidData("Informe um telefone válido com DDD.");
        var digits = new string(input.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length is < 10 or > 15) throw new InvalidData("Informe um telefone com 10 a 15 dígitos, incluindo o DDD.");
        return input.StartsWith('+') ? "+" + digits : digits;
    }
}
