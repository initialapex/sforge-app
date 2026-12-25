using System.Windows.Input;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Views;

/// <summary>Where the focus goes when the developer opens the card of a permission (risky-focus).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class WaitCardFocusTests
{
    [Theory]
    [InlineData(PermissionRisk.Normal)]
    [InlineData(PermissionRisk.Risky)]
    [InlineData(PermissionRisk.Unchecked)]
    public void AnOpenedPermission_HasTheFocusOnDeny_SoAnotherEnterAllowsNothing(PermissionRisk risk) => OneCardBench.Run(() => new OneCardBench(), null, b =>
    {
        b.Select(DetailTab.Spec);
        b.AskCommand("p", risk);

        b.Click("DetailWaitLineButton");

        Assert.Equal("DetailPermissionDeny-p", ViewHost.Focused);
        ViewHost.Press(Key.Enter);
        Assert.Empty(b.Agents.Answers);
    });
}
