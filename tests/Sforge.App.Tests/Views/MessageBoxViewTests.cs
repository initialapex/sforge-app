using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sforge.App.Core.Bridge;
using Sforge.App.Services;
using Sforge.App.Services.Web;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>What the view of the message box adds to its ViewModel, and what the web page may load.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class MessageBoxViewTests
{
    // The new chat and the conversation are two views on one box: the hidden one must not close the list.
    [Fact]
    [Trait("AC", "mention.pick")]
    public void InANewChat_TheListStaysOpen_WhileTheDeveloperTypes() => Alone(b => b.Mentions.Paths[A] = ["src/one.cs", "docs/two.md"], b =>
    {
        b.Click("NavChat");
        var text = (TextBox)b.WaitFor("chat-composer");
        b.Focus("chat-composer");

        foreach (var letter in "see @on")
        {
            // Not StartComposition: a fake keyboard of an earlier test completes the same composition once more.
            text.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, text, letter.ToString()))
            {
                RoutedEvent = TextCompositionManager.PreviewTextInputEvent,
            });
            text.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, text, letter.ToString()))
            {
                RoutedEvent = TextCompositionManager.TextInputEvent,
            });
            ViewHost.Drain();
        }

        var box = ((MessageBoxViewModel)text.DataContext).Mention;
        Assert.True(box.IsOpen);
        Assert.Equal(["src/one.cs"], box.Entries.Select(e => e.Path));
    });

    [Fact]
    [Trait("AC", "mention.pick")]
    public void AnAtTypedOverASelectedOne_OpensTheList_ButDeletingBehindOneDoesNot() => Alone(b => b.Mentions.Paths[A] = ["src/one.cs"], b =>
    {
        b.Click("NavChat");
        var text = (TextBox)b.WaitFor("chat-composer");
        b.Focus("chat-composer");
        var mention = ((MessageBoxViewModel)text.DataContext).Mention;

        b.Type("chat-composer", "@wt");
        text.Select(1, 2);
        ViewHost.Press(Key.Delete);
        text.SelectedText = string.Empty;
        ViewHost.Drain();
        Assert.Equal("@", text.Text);
        Assert.False(mention.IsOpen);

        b.Type("chat-composer", "@wt");
        text.SelectAll();
        foreach (var typed in new[] { TextCompositionManager.PreviewTextInputEvent, TextCompositionManager.TextInputEvent })
        {
            text.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, text, "@")) { RoutedEvent = typed });
        }

        ViewHost.Drain();
        Assert.Equal("@", text.Text);
        Assert.True(mention.IsOpen);
    });

    [Fact]
    [Trait("AC", "mention.pick")]
    public void AfterTheFilesWereReadAgain_TheFirstRowIsSelected()
    {
        using var h = new BoxHarness();
        h.Mentions.Paths[BoxHarness.App] = ["one.cs", "two.cs"];
        h.Box.Show("c");

        h.Type("@o @o");

        Assert.Equal((0, "1 / 2"), (h.Box.Mention.SelectedIndex, h.Box.Mention.CountText));
    }

    [Fact]
    [Trait("AC", "message-box.shared")]
    public void TheNewChat_HasRoomForSeveralLines() => Alone(_ => { }, b =>
    {
        b.Click("NavChat");
        Assert.True(b.WaitFor("chat-composer").ActualHeight >= 110);
    });

    [Fact]
    [Trait("AC", "attachments.paste")]
    public void APastedPicture_IsACard() => Alone(_ => { }, b =>
    {
        b.Click("NavChat");
        b.WaitFor("chat-composer");
        b.Focus("chat-composer");
        b.Pasting.Content = new ClipboardContent { Image = new ClipboardImage([1, 2, 3], 20, 10) };

        ApplicationCommands.Paste.Execute(null, b["chat-composer"]);

        b.WaitFor("AttachmentCard-1");
        Assert.True(b["chat-send"].IsEnabled);
    });

    [Fact]
    [Trait("AC", "message-box.shared")]
    public void OnTheStartPage_TheTextHasThreeLines_AndGrowsToEight() => Alone(_ => { }, b =>
    {
        b.WaitFor("NewTaskBox");
        double HeightOf(int lines)
        {
            b.Type("NewTaskBox", string.Join('\n', Enumerable.Range(1, lines)));
            return b["NewTaskBox"].ActualHeight;
        }

        var (one, three, four, eight) = (HeightOf(1), HeightOf(3), HeightOf(4), HeightOf(8));

        Assert.Equal(three, one, 1.0);
        Assert.True(three < four && four < eight, $"{three}, {four}, {eight}");
        Assert.Equal(eight, HeightOf(45), 1.0);
    });

    [Theory]
    [InlineData("NavChat")]
    [InlineData("WorkspaceChat-w1")]
    [Trait("AC", "message-box.shared")]
    public void Tab_GoesFromTheText_ToTheMode_ThenToTheButton(string place) => Alone(b => b.Put(A, new BenchWork("w1")), b =>
    {
        b.Click("NavWorkspaces");
        b.Click(place);
        b.WaitFor("chat-composer");
        b.Type("chat-composer", "hello");
        b.Focus("chat-composer");

        Assert.Equal(("chat-mode", "chat-send"), (Tab(), Tab()));
    });

    [Fact]
    [Trait("AC", "message-box.shared")]
    public void OnTheStartPage_Tab_GoesFromTheTextToTheRepository() => InGroup(_ => { }, b =>
    {
        b.WaitFor("NewTaskBox");
        b.Type("NewTaskBox", "hello");
        b.Focus("NewTaskBox");

        Assert.Equal("NewTaskRepoComboBox", Tab());
    });

    // The workspaces page gets its data only when it shows for the first time.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("AC", "home.start")]
    public void AStartedTask_HasTheKeyboardInItsBox_AlsoTheFirstOfARun(bool isPageVisited) => Alone(_ => { }, b =>
    {
        if (isPageVisited)
        {
            b.Click("NavWorkspaces");
            b.Click("NewTaskButton");
        }

        b.WaitFor("NewTaskBox");
        b.Type("NewTaskBox", "Add a dark mode");
        b.Shortcut(Key.Enter, ModifierKeys.Control);

        b.WaitForRightChat("Add a dark mode");
        Assert.Equal("chat-composer", Focused);
    });

    [Fact]
    [Trait("AC", "home.start")]
    public void AStartThatEndsElsewhere_TakesNoKeyboardLater() => Alone(_ => { }, b =>
    {
        var gate = new TaskCompletionSource();
        b.Hub.Changed += (_, _) => b.Claudes.ForEach(c => c.NextGate = gate);
        b.WaitFor("NewTaskBox");
        b.Type("NewTaskBox", "Add a dark mode");
        b.Click("NewTaskStart");
        b.Click("NavNotes");
        gate.SetResult();
        ViewHost.Drain();

        b.Click("NavWorkspaces");
        b.Click($"PendingTitle-{Assert.Single(b.Claudes).SessionId:D}");
        b.WaitForRightChat("Add a dark mode");

        Assert.NotEqual("chat-composer", Focused);
    });

    [Fact]
    [Trait("AC", "message-box.shared")]
    public void ThePermissionMenu_HasTheEdgeOfTheListOfFiles() => Alone(_ => { }, b =>
    {
        b.Click("NavChat");
        b.WaitFor("chat-mode");
        b.Click("chat-mode");

        var menu = Assert.Single(PresentationSource.CurrentSources.OfType<PresentationSource>().SelectMany(s => Below(s.RootVisual)).OfType<ContextMenu>());
        menu.UpdateLayout();
        var edges = Below(menu).OfType<Border>().Where(e => e.BorderThickness == new Thickness(1) && e.BorderBrush == menu.FindResource("App.Brush.Muted"));
        var edge = Assert.Single(edges);
        Assert.Equal(menu.Items.Count, Below(edge).OfType<MenuItem>().Count());
        menu.IsOpen = false;
        ViewHost.Drain();
    });

    [Theory]
    [InlineData(MentionKey.Escape)]
    [InlineData(MentionKey.Enter)]
    [Trait("AC", "mention.pick")]
    public void AClosedList_LeavesNothingToRead(MentionKey key)
    {
        using var h = new BoxHarness();
        h.Mentions.Paths[BoxHarness.App] = ["one.cs"];
        h.Box.Show("c");
        h.Type("@o");
        Assert.NotNull(h.Box.Mention.SpokenText);

        h.Box.Press(key);

        Assert.False(h.Box.Mention.IsOpen);
        Assert.Null(h.Box.Mention.SpokenText);
    }

    [Theory]
    [InlineData("https://sforge-ui.invalid/chat/index.html?in=page", true)]
    [InlineData("https://sforge-ui.invalid/chat/none.html", false)]
    [InlineData("https://sforge-ui.invalid/%2e%2e%5csforge-app.dll", false)]
    [InlineData("https://sforge-ui.invalid/..%2fsforge-app.dll", false)]
    [InlineData("https://example.com/chat/index.html", false)]
    [Trait("AC", "attachments.send")]
    public void ThePage_LoadsOnlyTheFilesOfTheWebFolder(string address, bool isThere) =>
        Assert.Equal(isThere, WebContent.FileOf(address, _ => null) is { } file && File.Exists(file));

    [Fact]
    [Trait("AC", "attachments.send")]
    public void ASentPicture_IsWhatTheClientNames()
    {
        Assert.Equal("named x", WebContent.FileOf("https://sforge-ui.invalid" + WebPages.SentPath + "x", part => "named " + part));
        Assert.Null(WebContent.FileOf("https://sforge-ui.invalid" + WebPages.SentPath + "x", _ => null));
    }

    private static string? Tab()
    {
        Assert.IsType<UIElement>(Keyboard.FocusedElement, exactMatch: false).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        ViewHost.Drain();
        return Focused;
    }

    private static IEnumerable<DependencyObject> Below(DependencyObject? root)
    {
        if (root is null)
        {
            yield break;
        }

        yield return root;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (var below in Below(VisualTreeHelper.GetChild(root, i)))
            {
                yield return below;
            }
        }
    }
}
