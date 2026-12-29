using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.ViewModels;
using Sforge.App.Views;

namespace Sforge.App.Tests.Views;

/// <summary>Where the focus lands after the click on a notice (never-steal-focus decision), and the question about an older version.</summary>
public sealed class TitleFocusTests
{
    [Theory]
    [InlineData("prompt:b", "b")]
    [InlineData("prompt:gone", "page")]
    [InlineData(null, "page")]
    public void TheFocus_GoesToTheCardOfTheMatter_ElseToThePage(string? matter, string expected) => AppResources.Run(() =>
    {
        var (panel, source) = Page();
        using var _ = source;

        Assert.True(TitleFocus.Move(panel, matter));

        Assert.Equal(expected, ((FrameworkElement)Keyboard.FocusedElement).Name);
    });

    [Fact]
    public void Enter_OnTheTitle_PressesNoDefaultButton_AndTheTitleIsNoStopOfTab() => AppResources.Run(() =>
    {
        var (panel, source) = Page();
        using var _ = source;
        TitleFocus.Move(panel, "prompt:b");
        var title = (TextBlock)Keyboard.FocusedElement;

        foreach (var key in new[] { Key.Enter, Key.Space })
        {
            var press = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
            title.RaiseEvent(press);
            Assert.True(press.Handled);
        }

        panel.Children.OfType<Button>().Single().Focus();
        Assert.False(title.Focusable);
    });

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, true)]
    public void TheOlderVersionQuestion_SaysWhichAgentsStop_AndCancelIsTheSafeDefault(int agents, bool isTold) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var question = new OlderVersionQuestion(new Localizer(AppLocale.TraditionalChinese), "0.10.0", agents);
        var window = new OlderVersionWindow { DataContext = question };
        try
        {
            var cancel = (Button)window.FindName("CancelButton");
            Assert.True(cancel is { IsDefault: true, IsCancel: true });
            Assert.Contains("0.10.0", question.QuestionText, StringComparison.Ordinal);
            Assert.Equal(isTold, question.AgentsText?.Contains('2') ?? false);
        }
        finally
        {
            window.Close();
        }
    });

    private static (StackPanel Panel, HwndSource Source) Page()
    {
        var panel = new StackPanel();
        foreach (var (name, of) in new[] { ("page", TitleFocus.Page), ("a", "prompt:a"), ("b", "prompt:b") })
        {
            var title = new TextBlock { Name = name, Text = name };
            TitleFocus.SetOf(title, of);
            panel.Children.Add(title);
        }

        panel.Children.Add(new Button { IsDefault = true });

        // Not shown in front: the tests must not take the developer's focus.
        var source = new HwndSource(new HwndSourceParameters("title-focus", 200, 200) { WindowStyle = unchecked((int)0x90000000), PositionX = -5000 }) { RootVisual = panel };
        panel.UpdateLayout();
        return (panel, source);
    }
}
