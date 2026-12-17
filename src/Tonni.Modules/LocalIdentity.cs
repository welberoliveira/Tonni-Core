namespace Tonni.Modules;

public sealed class Credential
{
    public Guid AccountId { get; set; }
    public string Login { get; set; } = "";
    public string? Email { get; set; }
    public bool EmailVerified { get; set; }
    public string? PasswordHash { get; set; }
    public bool Support { get; set; }
    public long Version { get; set; } = 1;
    public string? Totp { get; set; }
    public long LastTotp { get; set; } = -1;
}

public sealed class LoginSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public long Version { get; set; }
    public DateTimeOffset Expires { get; set; }
    public DateTimeOffset Seen { get; set; }
    public string? Device { get; set; }
    public DateTimeOffset? Mfa { get; set; }
    public bool Revoked { get; set; }
}

public sealed class AccountPreference
{
    public Guid AccountId { get; set; }
    public int Version { get; set; } = 1;
    public string? Phone { get; set; }
    public Guid? PreferredBranchId { get; set; }
    public string? ClimatePressureUnit { get; set; }
    public string? ClimateTemperatureUnit { get; set; }
    public string? ClimatePinnedScreens { get; set; }
    public string? ClimateOrderDirectoryPreferences { get; set; }
}

public sealed class NoticeRead : IBranchRecord
{
    public Guid AccountId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchId { get; set; }
    public string Kind { get; set; } = "";
    public Guid SourceId { get; set; }
    public DateTimeOffset ReadAt { get; set; }
}

public sealed class IdentityToken
{
    public string Hash { get; set; } = "";
    public string Purpose { get; set; } = "";
    public Guid AccountId { get; set; }
    public long Version { get; set; }
    public DateTimeOffset Expires { get; set; }
    public string? ProtectedData { get; set; }
}

public sealed class LoginLimit
{
    public string Key { get; set; } = "";
    public int Attempts { get; set; }
    public DateTimeOffset Until { get; set; }
}

public sealed class IdentityAudit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? AccountId { get; set; }
    public string Action { get; set; } = "";
    public string Result { get; set; } = "";
    public DateTimeOffset Created { get; set; }
}

public sealed class IdentityMail
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? CompanyId { get; set; }
    public string Payload { get; set; } = "";
    public DateTimeOffset Available { get; set; }
    public DateTimeOffset Expires { get; set; }
    public DateTimeOffset? Done { get; set; }
    public DateTimeOffset? Failed { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}
