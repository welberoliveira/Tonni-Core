using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web;

public sealed record SecurityAssetFormFields(SecurityAssetInput Input, SecurityAssetFieldConfiguration Fields);

public sealed class SecurityInitialEquipmentForm
{
    public SecurityAssetInput Input { get; set; } = new(Guid.Empty, Guid.Empty, "", null, null, null, null, null, null, null, Specifications: new());
    public string SystemKind { get; set; } = "";
    public bool UseClientAddress { get; set; } = true;
    public SecuritySiteAddress Address { get; set; } = new();
}
