using System.Windows.Automation;
using System.Windows.Controls;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using Sforge.App.Views.Tray;

namespace Sforge.App.Tests.Views;

/// <summary>The rail, the start screen and the tray menu have no entry to the notes or the issues.</summary>
public sealed class RemovedNotesAndIssuesTests
{
    [Fact]
    [Trait("AC", "shell.rail-without-notes-issues")]
    public void TheRail_IsNewTaskWorkspacesChat()
    {
        var shell = new MainViewModel(new FakeNavigationService(), new Localizer(AppLocale.TraditionalChinese));

        Assert.Equal(["NewTaskButton", "NavWorkspaces", "NavChat"], shell.NavigationItems.Select(i => i.AutomationId));
    }

    [Fact]
    [Trait("AC", "start.no-notes")]
    public void TheStartScreen_HasNoNotesButton_AndKeepsTheRest() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var files = new FakeFileSystem();
        var start = new StartViewModel(
            new RecentFolders(@"C:\data", files), new FakeSforgeService(), new FakeFolderPicker(), files, new Localizer(AppLocale.TraditionalChinese), @"C:\Users\dev");
        using var host = new ViewHost(new StartView { DataContext = start });

        Assert.True(host.Shows("StartLogo"));
        Assert.True(host.Shows("StartOpenFolder"));
        Assert.False(host.Shows("StartNotes"));
    });

    [Fact]
    [Trait("AC", "tray.menu-without-notes")]
    public void TheTrayMenu_IsOpenPauseNamesOnlyExit() => AppResources.Run(() =>
    {
        using var tray = new TrayIcon();

        var items = tray.ContextMenu!.Items.OfType<MenuItem>().Select(AutomationProperties.GetAutomationId);

        Assert.Equal(["TrayMenuOpen", "TrayMenuPauseNotices", "TrayMenuNamesOnly", "TrayMenuExit"], items);
    });
}
