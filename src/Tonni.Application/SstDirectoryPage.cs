namespace Tonni.Application;

public sealed record SstDirectoryPage<TFilter, TItem>(TFilter Filter, int Page, int Size, int Total, IReadOnlyList<TItem> Items)
{
    public int First => Items.Count == 0 ? 0 : (Page - 1) * Size + 1;
    public int Last => First == 0 ? 0 : First + Items.Count - 1;
    public int Pages => SstDirectoryPagination.Pages(Total, Size);
}

public static class SstDirectoryPagination
{
    public static IReadOnlyList<int> Sizes { get; } = [5, 10, 25, 50, 100];
    public static int Size(int? request) => request is null ? 25 : Sizes.Contains(request.Value)
        ? request.Value : throw new InvalidData("Selecione uma quantidade de linhas por página.");
    public static int Pages(int total, int size) => (int)Math.Max(1, (total + (long)size - 1) / size);
}
