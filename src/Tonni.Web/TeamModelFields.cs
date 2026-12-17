using System.Globalization;
using Tonni.Application;

namespace Tonni.Web;

public sealed record TeamModelFields(IReadOnlyList<TeamAccessModelChoice> Models, string? Selected,
    string ManualLabel = "Escolher perfil e permissões neste formulário", string Label = "Modelo de acesso")
{
    public static string Value(TeamAccessModelChoice model) =>
        string.Create(CultureInfo.InvariantCulture, $"{model.Id:D}:{model.Version}");

    public static TeamModelReference? Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var parts = input.Split(':', 2);
        if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "D", out var id) || id == Guid.Empty
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
            throw new InvalidData("Selecione um modelo de acesso válido.");
        return new(id, version);
    }
}
