using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sforge.App.ViewModels;

/// <summary>
/// What a Windows notice is about, as its click brings it back, also to a later run of the app that has nothing open yet.
/// Without a <see cref="Matter"/> it is the notice of several workspaces.
/// </summary>
internal sealed record NoticeArgument(string Repository)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>The id of the repository group that was open; null for a single repository.</summary>
    public string? Group { get; init; }

    public string? Workspace { get; init; }

    public Guid? Session { get; init; }

    /// <summary>The run of the app that showed the notice: the prompts of another run ended with it.</summary>
    public Guid Run { get; init; }

    /// <summary>The key of the matter (<see cref="Core.Hub.WaitingMatter"/>).</summary>
    public string? Matter { get; init; }

    public override string ToString() => JsonSerializer.Serialize(this, Json);

    /// <summary>Null for text that this app did not write.</summary>
    public static NoticeArgument? Parse(string? text)
    {
        try
        {
            return string.IsNullOrEmpty(text) ? null : JsonSerializer.Deserialize<NoticeArgument>(text, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
