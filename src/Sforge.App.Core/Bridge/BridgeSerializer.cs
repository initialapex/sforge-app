using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sforge.App.Core.Bridge;

/// <summary>Turns bridge messages into their JSON envelope and back.</summary>
public static class BridgeSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        AllowOutOfOrderMetadataProperties = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static string Serialize(BridgeMessage message) => JsonSerializer.Serialize(message, Options);

    /// <summary>
    /// The message in <paramref name="json"/>, or null when it is not valid JSON, has no known <c>type</c>, or
    /// misses a field. Page input is never trusted, so a bad message is dropped instead of thrown.
    /// </summary>
    public static BridgeMessage? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<BridgeMessage>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            // Thrown for an object without a type discriminator (the abstract base cannot be created).
            return null;
        }
    }
}
