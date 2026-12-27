using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>The one message box in the real window: beside the list, on the 對話 page, and on the start page.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class MessageBoxPlacesTests
{
    private static void OneWork(AppBench b) => b.Put(A, new BenchWork("w1"));

    private static MessageBoxView BoxAround(AppBench b, string id)
    {
        DependencyObject? element = b.WaitFor(id);
        while (element is not null and not MessageBoxView)
        {
            element = VisualTreeHelper.GetParent(element);
        }

        Assert.True(element is MessageBoxView, id + " is not in the shared message box.");
        return (MessageBoxView)element!;
    }

    private static void OpenChatOfWork(AppBench b, string row)
    {
        b.Click("NavWorkspaces");
        b.Click(row);
        b.WaitFor("DetailShowChat");
        b.Click("DetailShowChat");
    }

    [Fact]
    [Trait("AC", "message-box.shared")]
    public void EveryPlace_UsesTheSameBox() => Alone(OneWork, b =>
    {
        b.Click("NewTaskButton");
        BoxAround(b, "NewTaskBox");

        OpenChatOfWork(b, "WorkspaceOpen-w1");
        BoxAround(b, "chat-composer");

        b.Click("NavChat");
        BoxAround(b, "chat-composer");
    });

    [Fact]
    [Trait("AC", "message-box.shared")]
    public void TheWebPage_HasNoMessageBox()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "src", "Sforge.App.Web")))
        {
            folder = folder.Parent;
        }

        var page = File.ReadAllText(Path.Combine(folder!.FullName, "src", "Sforge.App.Web", "chat", "index.html"));
        Assert.DoesNotContain("chat-composer", page, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "message-box.behavior-kept")]
    public void TheStartPage_StartsInThePickedRepository() => InGroup(OneWork, b =>
    {
        b.Click("NewTaskButton");
        BoxAround(b, "NewTaskBox");
        b.Pick("NewTaskRepoComboBox", "tools");
        b.Type("NewTaskBox", "do it");

        b.Click("NewTaskStart");
        Until(() => b.Claudes.Count > 0, "the start of claude");

        Assert.Equal(B, b.Claudes[^1].Spec.WorkingDirectory);
    });

    [Fact]
    [Trait("AC", "mention.group")]
    public void AWorkspacesChat_SearchesItsWorktree_AndTheOtherRepositoriesOnDisk() => InGroup(OneWork, b =>
    {
        OpenChatOfWork(b, "WorkspaceOpen-app-w1");
        BoxAround(b, "chat-composer");
        b.Focus("chat-composer");

        // Not StartComposition: a fake keyboard of an earlier test completes the same composition once more.
        foreach (var typed in new[] { TextCompositionManager.PreviewTextInputEvent, TextCompositionManager.TextInputEvent })
        {
            b["chat-composer"].RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, b["chat-composer"], "@")) { RoutedEvent = typed });
        }
        ViewHost.Drain();

        var worktree = b.Hub.State.Workspaces.Single(w => w.Id == "w1").Path;
        Assert.Equal(new[] { worktree, B, C }.Order(), b.Mentions.Asked.Order());
    });
}
