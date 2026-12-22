using System.IO;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The title bar's model button and menu (mockup model-menu-v1).</summary>
public sealed class ModelMenuTests
{
    private const string Data = @"C:\data";
    private const string File = @"C:\data\settings.json";

    private readonly FakeFileSystem _files = new();
    private readonly FakeNotifications _notifications = new();

    private ModelMenuViewModel Create(AppLocale locale = AppLocale.TraditionalChinese, IFileSystem? files = null, params string[] launchArguments) =>
        new(new AgentModelSetting(new AppSettings(Data, files ?? _files), launchArguments), new Localizer(locale), _notifications);

    private void Saved(string model) => _files.Files[File] = $$"""{"model": "{{model}}"}""";

    private AgentModel OnDisk() => new AppSettings(Data, _files).LoadModel();

    private static AgentModel Checked(ModelMenuViewModel menu) => menu.Options.Single(o => o.IsChecked).Model;

    [Fact]
    [Trait("AC", "agent-model.menu-pick")]
    public void NothingSaved_ShowsTheDefault_AndTheFiveChoices()
    {
        var menu = Create();

        Assert.Equal("新 agent：預設", menu.ButtonText);
        Assert.Equal("新開 agent 的模型：預設", menu.ButtonName);
        Assert.Equal("新開 agent 的模型", menu.HeaderText);
        Assert.Equal("已啟動的 agent 和舊對話不變", menu.ScopeText);
        Assert.Equal(["預設", "Fable", "Opus", "Sonnet", "Haiku"], menu.Options.Select(o => o.Text));
        Assert.Equal(
            ["ModelMenuDefault", "ModelMenuFable", "ModelMenuOpus", "ModelMenuSonnet", "ModelMenuHaiku"],
            menu.Options.Select(o => o.AutomationId));
        Assert.Equal(["跟隨 Claude Code 設定", null, null, null, null], menu.Options.Select(o => o.Detail));
        Assert.Equal(AgentModel.Default, Checked(menu));
    }

    [Fact]
    [Trait("AC", "agent-model.menu-pick")]
    public void Pick_Saves_AndTheButtonAndCheckFollow_WithoutAMessage()
    {
        var menu = Create();
        var changed = new List<string?>();
        menu.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        menu.IsOpen = true;

        menu.PickCommand.Execute(AgentModel.Opus);

        Assert.Equal(AgentModel.Opus, OnDisk());
        Assert.False(menu.IsOpen);
        Assert.Equal("新 agent：Opus", menu.ButtonText);
        Assert.Equal("新開 agent 的模型：Opus", menu.ButtonName);
        Assert.Contains(nameof(menu.ButtonText), changed);
        Assert.Contains(nameof(menu.ButtonName), changed);
        Assert.Equal(AgentModel.Opus, Checked(menu));
        Assert.Empty(_notifications.Shown);
        Assert.Empty(_notifications.WithAction);
    }

    [Fact]
    [Trait("AC", "agent-model.menu-pick")]
    public void PickTheCheckedChoice_OnlyCloses()
    {
        var menu = Create();
        menu.IsOpen = true;

        menu.PickCommand.Execute(AgentModel.Default);

        Assert.False(menu.IsOpen);
        Assert.False(_files.Files.ContainsKey(File));
        Assert.Empty(_notifications.Shown);
    }

    [Fact]
    [Trait("AC", "agent-model.menu-pick")]
    public void EnglishRun_UsesTheEnglishTexts()
    {
        Saved("opus");

        var menu = Create(AppLocale.English);

        Assert.Equal("New agents: Opus", menu.ButtonText);
        Assert.Equal("Model of new agents: Opus", menu.ButtonName);
        Assert.Equal("Model of new agents", menu.HeaderText);
        Assert.Equal("Started agents and old chats keep theirs", menu.ScopeText);
        Assert.Equal("Default", menu.Options[0].Text);
        Assert.Equal("Follows your Claude Code settings", menu.Options[0].Detail);
    }

    [Fact]
    [Trait("AC", "agent-model.save-failed")]
    public void FailedSave_SaysWhy_AndKeepsTheOldModel()
    {
        var menu = Create(files: new ReadOnlyFileSystem("""{"model": "opus"}"""));

        menu.PickCommand.Execute(AgentModel.Haiku);

        Assert.Equal(["沒有儲存模型設定，新開的 agent 仍用「Opus」：denied"], _notifications.Shown);
        Assert.Equal("新 agent：Opus", menu.ButtonText);
        Assert.Equal(AgentModel.Opus, Checked(menu));
    }

    [Theory]
    [Trait("AC", "agent-model.launch-override")]
    [InlineData("--model", "haiku")]
    [InlineData("--model=haiku")]
    [InlineData("--strict-mcp-config", "--model", "sonnet", "--model=haiku")]
    [InlineData("--model=sonnet", "--model", "haiku")]
    public void LaunchModel_IsOnTheButton_WhileTheCheckStaysOnTheSavedChoice(params string[] launchArguments)
    {
        Saved("opus");

        var menu = Create(launchArguments: launchArguments);

        Assert.Equal("新 agent：haiku", menu.ButtonText);
        Assert.Equal(AgentModel.Opus, Checked(menu));
        Assert.Equal(
            "這次啟動用 --claude-args 指定了 --model haiku，新開的 agent 都用它。這裡的選擇會儲存，等啟動時不再指定才生效。",
            menu.NoteText);
    }

    [Fact]
    [Trait("AC", "agent-model.launch-override")]
    public void PickWithALaunchModel_Saves_KeepsTheButton_AndSaysSo()
    {
        Saved("opus");
        var menu = Create(launchArguments: ["--model", "haiku"]);

        menu.PickCommand.Execute(AgentModel.Sonnet);

        Assert.Equal(AgentModel.Sonnet, OnDisk());
        Assert.Equal(AgentModel.Sonnet, Checked(menu));
        Assert.Equal("新 agent：haiku", menu.ButtonText);
        Assert.Equal(["已儲存 Sonnet。這次啟動仍使用 --claude-args 指定的 haiku。"], _notifications.Shown);
    }

    [Fact]
    [Trait("AC", "agent-model.launch-override")]
    public void LaunchArgumentsWithoutAModel_HaveNoNote()
    {
        Saved("opus");

        var menu = Create(launchArguments: ["--strict-mcp-config"]);

        Assert.Null(menu.NoteText);
        Assert.Equal("新 agent：Opus", menu.ButtonText);
    }

    // Holds one text for every file, and every write throws.
    private sealed class ReadOnlyFileSystem(string text) : IFileSystem
    {
        public bool DirectoryExists(string path) => true;

        public bool FileExists(string path) => true;

        public bool DirectoryHasEntries(string path) => true;

        public string? ReadAllText(string path) => text;

        public void WriteAllText(string path, string contents) => throw new IOException("denied");
    }
}
