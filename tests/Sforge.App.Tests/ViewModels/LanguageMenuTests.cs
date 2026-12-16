using System.IO;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The title bar's language button and menu (locale-setting, mockup language-menu-v1).</summary>
public sealed class LanguageMenuTests
{
    private const string Data = @"C:\data";
    private const string File = @"C:\data\settings.json";

    private readonly FakeFileSystem _files = new();
    private readonly FakeNotifications _notifications = new();

    private LanguageMenuViewModel Create(AppLocale run, AppLocale windows, AppLocale? option = null, IFileSystem? files = null) =>
        new(new LanguageState(run, windows, option), new Localizer(run), new AppSettings(Data, files ?? _files), _notifications);

    private void Saved(string locale) => _files.Files[File] = $$"""{"locale": "{{locale}}"}""";

    private static LocaleChoice Checked(LanguageMenuViewModel menu) => menu.Options.Single(o => o.IsChecked).Choice;

    [Fact]
    [Trait("AC", "language.menu")]
    public void NothingSaved_ChecksFollowWindows_AndNamesTheWindowsLanguage()
    {
        var menu = Create(AppLocale.TraditionalChinese, AppLocale.English);

        Assert.Equal("介面語言", menu.HeaderText);
        Assert.Equal(["LanguageMenuSystem", "LanguageMenuZhTw", "LanguageMenuEn"], menu.Options.Select(o => o.AutomationId));
        Assert.Equal([LocaleChoice.System, LocaleChoice.TraditionalChinese, LocaleChoice.English], menu.Options.Select(o => o.Choice));
        Assert.Equal("跟隨 Windows", menu.Options[0].Text);
        Assert.Equal("目前是 English", menu.Options[0].Detail);
        Assert.Null(menu.Options[1].Detail);
        Assert.Null(menu.Options[2].Detail);
        Assert.Equal(LocaleChoice.System, Checked(menu));
        Assert.Null(menu.NoteText);
    }

    [Fact]
    [Trait("AC", "language.menu")]
    public void PickAnotherLanguage_Saves_Closes_AndOffersARestart()
    {
        var menu = Create(AppLocale.TraditionalChinese, AppLocale.English);
        var restarts = 0;
        menu.RestartRequested += (_, _) => restarts++;
        menu.IsOpen = true;

        menu.PickCommand.Execute(LocaleChoice.English);

        Assert.Equal(LocaleChoice.English, new AppSettings(Data, _files).LoadLocale());
        Assert.False(menu.IsOpen);
        var shown = Assert.Single(_notifications.WithAction);
        Assert.Equal("介面語言改成 English，下次啟動時套用。", shown.Message);
        Assert.Equal("立即重新啟動", shown.ActionText);
        Assert.Equal(TimeSpan.FromSeconds(10), shown.Duration);
        Assert.Empty(_notifications.Shown);
        Assert.Equal(LocaleChoice.English, Checked(menu));
        Assert.Equal("已儲存，下次啟動時套用。", menu.NoteText);

        Assert.Equal(0, restarts);
        shown.Action();
        Assert.Equal(1, restarts);
    }

    [Fact]
    [Trait("AC", "language.menu")]
    public void PickTheRunsLanguage_SavesWithoutARestart_AndTheNoteGoes()
    {
        var menu = Create(AppLocale.TraditionalChinese, AppLocale.English);
        menu.PickCommand.Execute(LocaleChoice.English);

        menu.PickCommand.Execute(LocaleChoice.TraditionalChinese);

        Assert.Equal(LocaleChoice.TraditionalChinese, new AppSettings(Data, _files).LoadLocale());
        Assert.Equal(["已儲存介面語言設定。"], _notifications.Shown);
        Assert.Single(_notifications.WithAction);
        Assert.Equal(LocaleChoice.TraditionalChinese, Checked(menu));
        Assert.Null(menu.NoteText);
    }

    [Fact]
    [Trait("AC", "language.menu")]
    public void PickTheCheckedChoice_OnlyCloses()
    {
        var menu = Create(AppLocale.TraditionalChinese, AppLocale.English);
        menu.IsOpen = true;

        menu.PickCommand.Execute(LocaleChoice.System);

        Assert.False(menu.IsOpen);
        Assert.False(_files.Files.ContainsKey(File));
        Assert.Empty(_notifications.Shown);
        Assert.Empty(_notifications.WithAction);
    }

    [Fact]
    [Trait("AC", "language.menu")]
    public void SavedChoice_IsChecked_AndANoteSaysWhenItDiffersFromTheRun()
    {
        Saved("en");

        var menu = Create(AppLocale.TraditionalChinese, AppLocale.TraditionalChinese);

        Assert.Equal(LocaleChoice.English, Checked(menu));
        Assert.Equal("已儲存，下次啟動時套用。", menu.NoteText);
    }

    [Fact]
    [Trait("AC", "language.menu")]
    public void LocaleOptionRun_ShowsTheOptionNote_WhateverIsSaved()
    {
        Saved("zh-TW");

        var menu = Create(AppLocale.English, AppLocale.TraditionalChinese, option: AppLocale.English);

        Assert.Equal("EN", menu.ButtonText);
        Assert.Equal(LocaleChoice.TraditionalChinese, Checked(menu));
        Assert.Equal("This run is fixed to en by --locale; the choice here applies from the next launch.", menu.NoteText);
    }

    [Fact]
    [Trait("AC", "language.menu")]
    public void FailedSave_SaysWhy_AndKeepsTheOldCheck()
    {
        var menu = Create(AppLocale.TraditionalChinese, AppLocale.English, files: new ReadOnlyFileSystem());

        menu.PickCommand.Execute(LocaleChoice.English);

        Assert.Equal(["沒有儲存介面語言：The disk is full."], _notifications.Shown);
        Assert.Empty(_notifications.WithAction);
        Assert.Equal(LocaleChoice.System, Checked(menu));
        Assert.Null(menu.NoteText);
    }

    [Fact]
    [Trait("AC", "language.menu")]
    public void ChineseRun_ButtonAndChoices()
    {
        var menu = Create(AppLocale.TraditionalChinese, AppLocale.English);

        Assert.Equal("中文", menu.ButtonText);
        Assert.Equal("介面語言：繁體中文", menu.ButtonName);
        Assert.Equal(["跟隨 Windows", "繁體中文", "English"], menu.Options.Select(o => o.Text));
    }

    [Fact]
    [Trait("AC", "language.menu")]
    public void EnglishRun_ButtonAndChoices()
    {
        var menu = Create(AppLocale.English, AppLocale.TraditionalChinese);

        Assert.Equal("EN", menu.ButtonText);
        Assert.Equal("UI language: English", menu.ButtonName);
        Assert.Equal("UI language", menu.HeaderText);
        Assert.Equal(["Follow Windows", "繁體中文", "English"], menu.Options.Select(o => o.Text));
        Assert.Equal("Currently 繁體中文", menu.Options[0].Detail);
    }

    [Fact]
    [Trait("AC", "language.menu")]
    public void EnglishRun_SavedMessages()
    {
        var menu = Create(AppLocale.English, AppLocale.English);

        menu.PickCommand.Execute(LocaleChoice.TraditionalChinese);
        menu.PickCommand.Execute(LocaleChoice.English);

        Assert.Equal("UI language set to 繁體中文. It applies at the next launch.", Assert.Single(_notifications.WithAction).Message);
        Assert.Equal("Restart now", _notifications.WithAction[0].ActionText);
        Assert.Equal(["UI language setting saved."], _notifications.Shown);
    }

    // Holds nothing, and every write throws.
    private sealed class ReadOnlyFileSystem : IFileSystem
    {
        public bool DirectoryExists(string path) => true;

        public bool FileExists(string path) => false;

        public bool DirectoryHasEntries(string path) => true;

        public string? ReadAllText(string path) => null;

        public void WriteAllText(string path, string text) => throw new IOException("The disk is full.");
    }
}
