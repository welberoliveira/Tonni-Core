using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web;

internal sealed record PestInspectionDraft(string Form, Guid? Order, Guid? Client, Guid? Area, string Category,
    Guid AssetOperation, PestInspectionInput Input, Guid? PointOperation = null)
{
    internal string Return(Guid token, Guid? point = null) => QueryHelpers.AddQueryString(Form, new Dictionary<string, string?>
    {
        ["rascunhoInspecao"] = token.ToString("D"),
        ["pontoCriado"] = point?.ToString("D")
    });
}

public sealed class PestInspectionDrafts(LocalFormDrafts store, Access access, PestMonitoring monitoring)
{
    internal string Start(HttpRequest request, PestInspectionDraft draft)
    {
        var size = 2048L + 2L * (draft.Form.Length + (draft.Input.Observed?.Length ?? 0)
            + (draft.Input.Evidence?.Length ?? 0) + (draft.Input.Action?.Length ?? 0));
        if (size > 20_000) throw new InvalidData("Confira o tamanho dos dados da inspeção.");
        var id = store.Save(access, draft, size);
        return QueryHelpers.AddQueryString($"{request.PathBase}/areas-pragas/novo", "rascunhoInspecao", id.ToString("D"));
    }

    internal PestInspectionDraft Read(Guid token) => store.Read<PestInspectionDraft>(access, token)
        ?? throw new InvalidData("O rascunho da inspeção expirou. Abra a inspeção e tente novamente.");

    internal async Task<PestInspectionDraft> SourceAsync(Guid token, bool saving, CancellationToken ct)
    {
        var draft = Read(token);
        await monitoring.CheckInspectionAssetOriginAsync(draft.Order, draft.Client, saving, ct);
        return draft;
    }
}
