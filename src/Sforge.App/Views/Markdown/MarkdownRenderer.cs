using System.Windows.Documents;
using Sforge.App.Services;

namespace Sforge.App.Views.Markdown;

/// <summary>
/// Turns the markdown of req texts and inbox cards into WPF blocks (markdown-sections, markdown-subset): bold,
/// italic, inline code in the mono font on the code background, lists, and http/https links that open through
/// <see cref="ILinkOpener"/> (markdown-links); anything else shows as its plain text.
/// </summary>
public sealed class MarkdownRenderer
{
    private readonly ILinkOpener _links;

    public MarkdownRenderer(ILinkOpener links)
    {
        ArgumentNullException.ThrowIfNull(links);
        _links = links;
    }

    /// <summary>The blocks of <paramref name="markdown"/>; none for null or empty text.</summary>
    public IReadOnlyList<Block> Render(string? markdown) =>
        throw new NotImplementedException($"Target stub: rendering markdown with {_links.GetType().Name} is not implemented.");
}
