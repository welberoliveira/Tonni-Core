using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Tonni.Application;

public sealed partial class SstStructure
{
    internal DateOnly? ReadBirthDate(Guid worker, string? token)
    {
        if (token is null) return null;
        try
        {
            var value = BirthDateProtector(worker).Unprotect(token);
            return DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        catch (Exception error) when (error is CryptographicException or FormatException)
        {
            throw new ExternalUnavailable("Não foi possível conferir a data usada na periodicidade do PCMSO.");
        }
    }

    internal string? ProtectBirthDate(Guid worker, DateOnly? birthDate) =>
        birthDate is DateOnly day ? BirthDateProtector(worker).Protect(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null;

    private IDataProtector BirthDateProtector(Guid worker) =>
        (protection ?? throw new ExternalUnavailable("A proteção da data de nascimento está indisponível."))
            .CreateProtector("Tonni.Sst.Trabalhador.Nascimento.v1", $"{Company:D}/{Branch:D}/{worker:D}");
}
