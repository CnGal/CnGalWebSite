#nullable enable
using System.Text.Json.Nodes;

namespace CnGalWebSite.Extensions;

public static class JsonNodeExtensions
{
    public static bool ReadBoolCompatible(this JsonNode? node)
    {
        if (node is not JsonValue value)
            return false;

        if (value.TryGetValue<bool>(out var flag))
            return flag;

        if (value.TryGetValue<int>(out var number))
            return number != 0;

        return value.TryGetValue<string>(out var text) &&
            (text == "1" || (bool.TryParse(text, out flag) && flag));
    }
}
