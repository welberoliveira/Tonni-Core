using System.Xml;

namespace Tonni.Application;

internal sealed class FiscalSchemaResolver(string directory) : XmlUrlResolver
{
    public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
    {
        if (!absoluteUri.IsFile || !string.Equals(Path.GetDirectoryName(absoluteUri.LocalPath), directory, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetExtension(absoluteUri.LocalPath), ".xsd", StringComparison.OrdinalIgnoreCase))
            throw new XmlException("Referência de esquema fora do diretório fiscal.");
        return base.GetEntity(absoluteUri, role, ofObjectToReturn);
    }
}
