using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The repositories of the open group as the title bar and the rail show them.</summary>
public sealed class GroupStatusTests : IDisposable
{
    private const string A = GroupHarness.A;
    private const string B = GroupHarness.B;
    private const string C = GroupHarness.C;
    private static readonly DateTimeOffset Now = GroupHarness.Now;

    private readonly GroupHarness _h = new();

    public void Dispose() => _h.Dispose();

    private void Open()
    {
        _h.Open.Open(GroupHarness.Group);
        _h.Open.Enter(A);
        _h.Hub.Apply(new RepositoryOpened(A, Now));
    }

    private void ListA(params WorkspaceInfo[] workspaces) => _h.Hub.Apply(new WorkspacesListed(workspaces, Now));

    private RepositoryStatus Status(string repository) => _h.Status.Repositories.Single(r => r.Path == repository);

    private NavigationItem Rail(string id) => _h.Shell.NavigationItems.Single(i => i.AutomationId == id);

    [Fact]
    [Trait("AC", "overview.waiting")]
    public void WhatWaits_IsCountedByRow_InItsRepositoryAndInTheRail()
    {
        Open();
        ListA(GroupHarness.Ws(A, "a1"));
        _h.Hub.Apply(new DetailsRead("a1", GroupHarness.Asks("a1", 2).Req, null, Now));
        _h.Read(B, [GroupHarness.Ws(B, "b1"), GroupHarness.Ws(B, "b2", "pr")], [GroupHarness.Asks("b1", 1)], merged: ["b2"]);
        _h.Read(C, []);
        var chat = Guid.NewGuid();
        _h.Hub.Apply(new AgentSessionOpened(chat, "b1", "lead", Now) { Repository = B });
        _h.Hub.Apply(new AgentSessionEnded(chat, false, 7, "boom", Now));

        Assert.Equal([("Title a1", "waiting"), ("Title b1", "failed"), ("Title b2", "close")], _h.List.Rows().Select(w => (w.Title, w.StateKey)));
        Assert.Contains("2", _h.List.Rows()[0].ReasonText, StringComparison.Ordinal);
        Assert.Contains("7", _h.List.Rows()[1].ReasonText, StringComparison.Ordinal);
        Assert.Equal((1, 2, 0), (Status(A).WaitingCount, Status(B).WaitingCount, Status(C).WaitingCount));
        Assert.Equal(3, Rail("NavWorkspaces").Count);

        _h.Hub.Apply(new AgentFailureDismissed(chat, Now));
        _h.Read(B, [GroupHarness.Ws(B, "b1")], [GroupHarness.Asks("b1", 0)]);

        Assert.Equal(["Title a1"], _h.List.Rows().Where(w => w.IsWaiting).Select(w => w.Title));
        Assert.Equal(1, Rail("NavWorkspaces").Count);
    }

    [Fact]
    [Trait("AC", "waiting.counts")]
    public void TheChatsNumber_SaysThatTheWorkspacesIncludeIt()
    {
        Open();
        ListA(GroupHarness.Ws(A, "a1"));
        _h.Hub.Apply(new DetailsRead("a1", GroupHarness.Asks("a1", 2).Req, null, Now));
        var chat = Guid.NewGuid();
        _h.Hub.Apply(new AgentSessionOpened(chat, null, "chat", Now));
        _h.Hub.Apply(new AgentSessionEnded(chat, false, 7, "boom", Now));

        var (workspaces, chats) = (Rail("NavWorkspaces"), Rail("NavChat"));
        Assert.Equal((2, false, "全部 repo 共 2 件等你"), (workspaces.Count, workspaces.IsCountIncluded, workspaces.ToolTipText));
        Assert.Equal((1, true, "a 有 1 個對話等你，已算在工作區的 2 件裡"), (chats.Count, chats.IsCountIncluded, chats.ToolTipText));

        _h.Hub.Apply(new AgentFailureDismissed(chat, Now));

        Assert.Equal((0, null), (chats.Count, chats.ToolTipText));
    }

    [Fact]
    [Trait("AC", "overview.lists")]
    public void ARepositoryThatCannotBeRead_SaysWhy_AndTheRestCounts()
    {
        Open();
        ListA(GroupHarness.Ws(A, "a1"));
        Assert.Equal("讀取中…", _h.List.Repositories.Single(r => r.Path == B).MessageText);

        _h.Files.Files.Remove(B + @"\.sforge.json");
        _h.Read(B, [], error: "failed");
        _h.Files.Directories.Remove(C);
        _h.Read(C, [], error: "failed");

        Assert.Equal((false, true, true), (Status(A).IsUnreadable, Status(B).IsUnreadable, Status(C).IsUnreadable));
        Assert.Equal((true, false), (_h.Status.FolderExists(B), _h.Status.FolderExists(C)));
        Assert.Equal("讀不到：這個 repo 還沒啟用 sforge", Status(B).StateText);
        Assert.Equal("讀不到：找不到資料夾", Status(C).StateText);
        Assert.Equal(["讀不到：這個 repo 還沒啟用 sforge", "讀不到：找不到資料夾"], _h.List.Repositories.Skip(1).Select(r => r.MessageText));
        Assert.Single(_h.List.Rows());
        Assert.Equal("目前", _h.List.Repositories[0].CurrentText);
    }

    [Fact]
    [Trait("AC", "overview.lists")]
    public void ARepositoryWithoutSforge_IsUnreadable_AlthoughItsListSucceeds()
    {
        Open();
        _h.Files.Files.Remove(B + @"\.sforge.json");

        _h.Read(B, []);

        Assert.Equal((true, "讀不到：這個 repo 還沒啟用 sforge"), (Status(B).IsUnreadable, Status(B).StateText));
    }

    [Fact]
    [Trait("AC", "overview.lists")]
    public async Task Refresh_ReadsEveryRepositoryAgain()
    {
        Open();

        await _h.List.RefreshCommand.ExecuteAsync(null);

        Assert.Equal((1, 1), (_h.Feeds[B].Refreshes, _h.Feeds[C].Refreshes));
    }

    [Fact]
    [Trait("AC", "references.which")]
    public void TheLineAboutTheAgents_NamesTheOthers_OrSaysTheSwitchIsOff()
    {
        _h.Files.Files[B + @"\.sforge.json"] = """{"baseBranch":"develop"}""";
        Open();
        Assert.Equal("agent 可讀：b、c（develop 的最新版，唯讀）", _h.Status.AgentsReadText);

        _h.Open.Open(GroupHarness.Group with { AgentsRead = false });

        Assert.Equal("agent 只能讀自己的 repo", _h.Status.AgentsReadText);
    }

    [Fact]
    public async Task TheMenuOfTheRepository_NamesTheBranchesThatTheAgentsRead()
    {
        var window = _h.Window();
        await window.OpenGroupAsync(GroupHarness.Group);
        Assert.Equal("agent 可讀：b、c（develop 的最新版，唯讀）", window.RepoMenu!.AgentsReadText);

        _h.Files.Files[C + @"\.sforge.json"] = """{"baseBranch":"main"}""";
        await window.SwitchRepositoryAsync(B);

        Assert.Equal("agent 可讀：a 的 develop、c 的 main（最新版，唯讀）", window.RepoMenu!.AgentsReadText);
    }

    [Fact]
    [Trait("AC", "overview.lists")]
    public void RepositoriesOfTheSameName_AreToldApartByTheirParentFolder()
    {
        const string other = @"C:\old\a";
        Open();
        _h.Files.Directories.Add(other);

        _h.Open.Open(GroupHarness.Group with { Folders = [A, other, B] });

        Assert.Equal(["work/a", "old/a", "b"], _h.Status.Repositories.Select(r => r.Key));
    }

    // New items in an open menu take the focused one away, which closes the menu.
    [Fact]
    public async Task TheRepositoryMenuKeepsItsItems_WhenACountChanges()
    {
        var window = _h.Window();
        await window.OpenGroupAsync(GroupHarness.Group);
        var menu = window.RepoMenu!;
        var before = menu.Repositories;
        var items = before.ToList();
        var changed = new List<string?>();
        items[1].PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _h.Read(B, [GroupHarness.Ws(B, "b1")], [GroupHarness.Asks("b1", 1)]);

        Assert.Same(menu, window.RepoMenu);
        Assert.Same(before, menu.Repositories);
        Assert.Equal(items, menu.Repositories);
        Assert.Equal(1, items[1].WaitingCount);
        Assert.StartsWith("b, ", items[1].AccessibleName);
        Assert.Contains(nameof(RepoMenuRepository.WaitingCount), changed);
        Assert.Contains(nameof(RepoMenuRepository.AccessibleName), changed);
    }
}
