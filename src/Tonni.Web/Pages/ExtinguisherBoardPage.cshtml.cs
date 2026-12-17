using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherBoardPageModel(ExtinguisherBoard board, TeamAdministration team, Access access) : RecordForm
{
    public ExtinguisherBoardResult? Result { get; private set; }
    public bool MayManage => board.MayManage;
    public bool MayReviewReadyNotice => ExtinguisherReadyNotices.CanUse(access.Unit);
    public IReadOnlyList<TeamMember> Technicians { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(string? visao, string? q, Guid? tecnico, DateOnly? inicio, DateOnly? fim,
        string? coluna, int? p, CancellationToken ct)
    {
        board.Require();
        if (MayManage) Technicians = await team.AssigneesAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros do quadro.");
            Result = await board.ReadAsync(new(visao, q, tecnico, inicio, fim, coluna, p ?? 1), ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public string Link(string view, string? column = null, int? page = null)
    {
        var filter = Result?.Filter;
        return QueryHelpers.AddQueryString(Request.PathBase + ExtinguisherBoard.Path, new Dictionary<string, string?>
        {
            ["visao"] = view, ["q"] = filter?.Search, ["tecnico"] = filter?.Technician?.ToString("D"),
            ["inicio"] = filter?.From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["fim"] = filter?.To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["coluna"] = column, ["p"] = page?.ToString(CultureInfo.InvariantCulture)
        });
    }
}
