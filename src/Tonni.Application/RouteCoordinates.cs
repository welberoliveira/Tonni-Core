using System.Globalization;

namespace Tonni.Application;

internal static class RouteCoordinates
{
    internal static void Normalize(Dictionary<string,string> data,bool required)
    {
        if(!required && !data.ContainsKey("latitude") && !data.ContainsKey("longitude"))return;
        foreach(var key in new[]{"latitude","longitude"})
        {
            var text=data.GetValueOrDefault(key,"").Replace(',','.');
            var limit=key=="latitude"?90:180;
            if(!decimal.TryParse(text,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out var value) ||
                value < -limit || value > limit)
                throw new InvalidData("Informe latitude entre −90 e 90 e longitude entre −180 e 180. Use os dois campos.");
            data[key]=value.ToString("0.#######",CultureInfo.InvariantCulture);
        }
    }
}
