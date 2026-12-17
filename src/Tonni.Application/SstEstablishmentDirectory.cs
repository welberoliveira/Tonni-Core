using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstEstablishmentFilter(string? Search, Guid? Parent, string? Name, string? Registration,
    string? Employer, string? Responsible, bool Archived, string? Order, int? Page, int? Size);

public sealed partial class SstStructure
{
    public async Task<SstDirectoryPage<SstEstablishmentFilter, SstStructureRow>> EstablishmentPageAsync(
        SstEstablishmentFilter input, CancellationToken ct)
    {
        Require(Establishments);
        var filter = input with
        {
            Search = CompanyService.Text(input.Search, "Busca", 150, false),
            Name = CompanyService.Text(input.Name, "Estabelecimento", 150, false),
            Registration = CompanyService.Text(input.Registration, "Inscrição", 20, false),
            Employer = CompanyService.Text(input.Employer, "Empregador", 150, false),
            Responsible = CompanyService.Text(input.Responsible, "Responsável", 150, false),
            Order = input.Order ?? "nome"
        };
        var size = SstDirectoryPagination.Size(filter.Size);
        var registration = CompanyService.RegistrationTerm(filter.Registration);
        if (filter is { Registration.Length: > 0 } && registration is null)
            throw new InvalidData("Informe uma inscrição com letras, números ou a máscara de CNPJ.");
        var rows = SearchRows(EstablishmentDirectoryRows().Where(row => row.Active != filter.Archived),
            Establishments, filter.Search, filter.Parent);
        if (filter.Name is { Length: > 0 } name) rows = rows.Where(row => row.Title.Contains(name));
        if (filter.Employer is { Length: > 0 } employer) rows = rows.Where(row => row.Context.Contains(employer));
        if (filter.Responsible is { Length: > 0 } responsible) rows = rows.Where(row => row.Form.Responsible!.Contains(responsible));
        if (registration is not null) rows = rows.Where(row => row.Form.TaxId!.Contains(registration));

        var sorted = filter.Order switch
        {
            "nome" => rows.OrderBy(row => row.Title),
            "-nome" => rows.OrderByDescending(row => row.Title),
            "inscricao" => rows.OrderBy(row => row.Form.TaxId).ThenBy(row => row.Title),
            "-inscricao" => rows.OrderByDescending(row => row.Form.TaxId).ThenBy(row => row.Title),
            "empregador" => rows.OrderBy(row => row.Context).ThenBy(row => row.Title),
            "-empregador" => rows.OrderByDescending(row => row.Context).ThenBy(row => row.Title),
            "responsavel" => rows.OrderBy(row => row.Form.Responsible).ThenBy(row => row.Title),
            "-responsavel" => rows.OrderByDescending(row => row.Form.Responsible).ThenBy(row => row.Title),
            "ultima-inspecao" => rows.OrderBy(row => !row.LastInspectionDay.HasValue).ThenBy(row => row.LastInspectionDay).ThenBy(row => row.Title),
            "-ultima-inspecao" => rows.OrderByDescending(row => row.LastInspectionDay).ThenBy(row => row.Title),
            _ => throw new InvalidData("Selecione uma ordenação de estabelecimentos.")
        };
        var total = await rows.CountAsync(ct);
        var page = Math.Clamp(filter.Page ?? 1, 1, SstDirectoryPagination.Pages(total, size));
        var selected = await sorted.ThenBy(row => row.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        await ReadAuditAsync(Branch, "sst.estrutura_listar", Establishments, ct);
        return new(filter, page, size, total, selected);
    }

    private IQueryable<SstStructureRow> EstablishmentDirectoryRows()
    {
        var inspections = SstInspections.VisibleRows(db, access).AsNoTracking()
            .Where(row => row.Active && row.Completed.HasValue && row.Day.HasValue)
            .OrderByDescending(row => row.Day).ThenByDescending(row => row.Completed).ThenByDescending(row => row.Number);
        return Rows(Establishments).Select(row => new SstStructureRow
        {
            Id = row.Id,
            Title = row.Title,
            Context = row.Context,
            Active = row.Active,
            Form = row.Form,
            LastInspectionId = inspections.Where(item => item.EstablishmentId == row.Id).Select(item => (Guid?)item.Id).FirstOrDefault(),
            LastInspectionDay = inspections.Where(item => item.EstablishmentId == row.Id).Select(item => item.Day).FirstOrDefault()
        });
    }

    private static string? NormalizeInspectionReportEmails(string input)
    {
        const string label = "E-mails para relatórios de inspeção";
        var value = CompanyService.Text(input, label, SstEstablishment.InspectionReportEmailsLimit, false);
        var recipients = value.Split([';', ',', '\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var normalized = string.Join("; ", recipients.Select(email => CompanyService.Email(email)).Distinct());
        return normalized.Length == 0 ? null : CompanyService.Text(normalized, label, SstEstablishment.InspectionReportEmailsLimit);
    }
}
