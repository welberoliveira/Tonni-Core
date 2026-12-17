using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstEmployerFilter(string? Search, string? Name, string? Email, string? Registration, string? State, string? Order,
    int? Page, int? Size);

public sealed partial class CompanyService
{
    public async Task<SstDirectoryPage<SstEmployerFilter, ClientRow>> SstEmployersAsync(SstEmployerFilter input, CancellationToken ct)
    {
        if (db.ProductSlug != "sst") throw new MissingRecord();
        access.Require(Permission.Clients);
        var filter = input with
        {
            Search = Text(input.Search, "Busca geral", 50, false),
            Name = Text(input.Name, "Nome", 150, false),
            Email = Text(input.Email, "E-mail", 254, false),
            Registration = Text(input.Registration, "Inscrição", 18, false),
            State = input.State ?? "ativos",
            Order = input.Order ?? "nome"
        };
        var registration = RegistrationTerm(filter.Registration);
        if (filter is { Registration.Length: > 0 } && registration is null)
            throw new InvalidData("Informe uma inscrição com letras, números ou a máscara de CPF ou CNPJ.");
        var size = SstDirectoryPagination.Size(filter.Size);
        var rows = filter.State switch
        {
            "ativos" => ClientRows().Where(row => row.Active),
            "arquivados" => ClientRows().Where(row => !row.Active),
            "todos" => ClientRows(),
            _ => throw new InvalidData("Selecione uma situação de empregador.")
        };
        if (filter.Search is { Length: > 0 } search)
        {
            var generalRegistration = RegistrationTerm(search);
            rows = rows.Where(row => row.Name.Contains(search) || row.Email.Contains(search)
                || (generalRegistration != null && row.Document != null && row.Document.Contains(generalRegistration)));
        }
        if (filter.Name is { Length: > 0 } name) rows = rows.Where(row => row.Name.Contains(name));
        if (filter.Email is { Length: > 0 } email) rows = rows.Where(row => row.Email.Contains(email));
        if (registration is not null)
            rows = rows.Where(row => row.Document != null && row.Document.Contains(registration));

        var sorted = filter.Order switch
        {
            "nome" => rows.OrderBy(row => row.Name),
            "-nome" => rows.OrderByDescending(row => row.Name),
            "email" => rows.OrderBy(row => row.Email).ThenBy(row => row.Name),
            "-email" => rows.OrderByDescending(row => row.Email).ThenBy(row => row.Name),
            "inscricao" => rows.OrderBy(row => row.Document).ThenBy(row => row.Name),
            "-inscricao" => rows.OrderByDescending(row => row.Document).ThenBy(row => row.Name),
            "situacao" => rows.OrderBy(row => row.Active).ThenBy(row => row.Name),
            "-situacao" => rows.OrderByDescending(row => row.Active).ThenBy(row => row.Name),
            _ => throw new InvalidData("Selecione uma ordenação de empregadores.")
        };
        var total = await rows.CountAsync(ct);
        var page = Math.Clamp(filter.Page ?? 1, 1, SstDirectoryPagination.Pages(total, size));
        var items = await sorted.ThenBy(row => row.LocalId).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        security.Log(access.BranchId, "sst.empregadores.listar");
        await db.SaveChangesAsync(ct);
        return new(filter, page, size, total, items);
    }

    internal static string? RegistrationTerm(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Any(character => !char.IsAsciiLetterOrDigit(character)
            && !char.IsWhiteSpace(character) && character is not ('.' or '-' or '/'))) return null;
        var token = string.Concat(value.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();
        return token.Length > 0 ? token : null;
    }
}
