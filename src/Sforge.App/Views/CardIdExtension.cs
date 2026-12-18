using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace Sforge.App.Views;

/// <summary>
/// The AutomationId of an agent card's element: <see cref="AgentCards"/>' IdPrefix, then <see cref="Name"/>, then the
/// value of <see cref="Path"/>, so <c>{views:CardId Permission-, Path=RequestId}</c> is InboxPermission-&lt;r&gt; in the
/// inbox and DetailPermission-&lt;r&gt; on the workshop.
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class CardIdExtension : MarkupExtension
{
    public CardIdExtension()
    {
    }

    public CardIdExtension(string name)
    {
        Name = name;
    }

    /// <summary>The part between the prefix and the value, such as <c>Permission-</c>.</summary>
    [ConstructorArgument("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>The data context's property whose value ends the id.</summary>
    public string Path { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var id = new MultiBinding { StringFormat = "{0}" + Name + "{1}" };
        id.Bindings.Add(new Binding { Path = new PropertyPath(AgentCards.IdPrefixProperty), RelativeSource = RelativeSource.Self });
        id.Bindings.Add(new Binding(Path));
        return id.ProvideValue(serviceProvider);
    }
}
