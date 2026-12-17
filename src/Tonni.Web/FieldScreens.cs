namespace Tonni.Web;

public static class FieldScreens
{
    public static IReadOnlyList<NavigationLink> Links { get; } =
    [
        new("/campo/checklist", "Checklist de campo"),
        new("/campo/fotos", "Fotos e evidências de campo"),
        new("/campo/assinatura", "Assinatura de campo"),
        new("/campo/andamento", "Atualização de status"),
        new("/campo/sincronizacao", "Fila de sincronização")
    ];
}
