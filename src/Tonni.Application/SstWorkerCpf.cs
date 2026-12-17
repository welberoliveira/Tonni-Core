using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstStructure
{
    private async Task UpdateLookupCpfAsync(SstWorker worker, SstStructureInput input, CancellationToken ct)
    {
        var supplied = !string.IsNullOrWhiteSpace(input.LookupCpf);
        if (!supplied && !input.RemoveLookupCpf) return;
        if (supplied && input.RemoveLookupCpf) throw new InvalidData("Informe um novo CPF ou marque a remoção da busca.");
        var hash = supplied ? await LookupCpfHashAsync(input.LookupCpf!, create: true, ct) : null;
        if (worker.CpfHash == hash) return;
        worker.CpfHash = hash;
        audit.Log(worker.Id, supplied ? "sst.trabalhador_cpf_configurar" : "sst.trabalhador_cpf_remover");
    }

    internal async Task<string?> LookupCpfHashAsync(string text, bool create, CancellationToken ct)
    {
        var cpf = Esocial.NormalizeDocument(text);
        if (cpf is not { Length: 11 } || cpf.Any(digit => !char.IsAsciiDigit(digit)) || cpf.All(digit => digit == cpf[0])
            || !SstEsocialEvents.ValidCpf(cpf)) throw new InvalidData("Informe um CPF completo e válido.");
        var protectedKey = await Local(db.SstWorkerCpfKeys).Select(row => row.ProtectedKey).SingleOrDefaultAsync(ct);
        if (protectedKey is null && !create) return null;
        var keeper = protection?.CreateProtector("Tonni.SST.Trabalhador.CpfBusca.v1", Company.ToString("D"), Branch.ToString("D"))
            ?? throw new ExternalUnavailable("A proteção da busca por CPF está indisponível.");
        byte[] key;
        if (protectedKey is null)
        {
            key = RandomNumberGenerator.GetBytes(32);
            db.SstWorkerCpfKeys.Add(new() { CompanyId = Company, BranchId = Branch, ProtectedKey = keeper.Protect(Convert.ToBase64String(key)) });
        }
        else
        {
            try { key = Convert.FromBase64String(keeper.Unprotect(protectedKey)); }
            catch (Exception error) when (error is CryptographicException or FormatException)
            { throw new ExternalUnavailable("Restaure as chaves originais de SST para usar a busca por CPF."); }
        }
        try { return Convert.ToHexString(HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(cpf))); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
