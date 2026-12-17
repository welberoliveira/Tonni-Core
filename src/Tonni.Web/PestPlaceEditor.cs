using Tonni.Application;

namespace Tonni.Web;

public sealed record PestPlaceEditor(IReadOnlyList<PestAddressOption> Addresses, Guid? Address, string? Site, int Limit);
