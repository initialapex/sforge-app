using System.Collections.Frozen;
using System.Globalization;

namespace Sforge.App.Core.Localization;

/// <summary>
/// Every text the app shows, in zh-TW and English, one entry per line. The same table goes to the web pages.
/// English plurals are written as <c>"{0} comment|{0} comments"</c>: argument {0} chooses the form
/// (1 takes the first form, every other number the second). zh-TW has one form.
/// </summary>
public static class Strings
{
    private static readonly (string Key, string ZhTw, string En)[] Entries =
    [
        ("app.title",            "sforge",                             "sforge"),
        ("nav.inbox",            "收件匣",                             "Inbox"),
        ("nav.workspaces",       "工作區",                             "Workspaces"),
        ("nav.chat",             "對話",                               "Chat"),
        ("chatPanel.toggle",     "收合或展開對話面板",                 "Collapse or expand the chat panel"),
        ("chatPanel.connecting", "正在連線網頁…",                      "Connecting to the web page…"),
        ("chatPanel.connected",  "網頁已連線 · {1} · {2} · {0} 個字串", "Web page connected · {1} · {2} · {0} string|Web page connected · {1} · {2} · {0} strings"),
        ("chatPanel.failed",     "網頁無法載入：{0}",                  "The web page did not load: {0}"),
        ("comments.count",       "{0} 則留言",                         "{0} comment|{0} comments"),
        ("web.bridgeTitle",      "橋接測試",                           "Bridge test"),
        ("web.received",         "收到 {0} 個字串 · {1} · {2}",        "Received {0} string · {1} · {2}|Received {0} strings · {1} · {2}"),

        // Start screen
        ("start.title",          "開啟一個 repo",                      "Open a repository"),
        ("start.lead",           "sforge 會檢查這台電腦和這個 repo 準備好了沒，缺什麼會告訴你怎麼補。", "sforge checks that this computer and the repository are ready, and tells you how to fix what is missing."),
        ("start.openFolder",     "開啟資料夾…",                        "Open folder…"),
        ("start.drop",           "或把資料夾拖進來",                   "or drop a folder here"),
        ("start.recent",         "最近開過的",                         "Recent"),
        ("start.recentEmpty",    "還沒有開過的資料夾",                 "No folders opened yet"),
        ("start.pickTitle",      "選擇 repo 資料夾",                   "Choose a repository folder"),
        ("start.workshops",      "{0} 個工作區",                       "{0} workspace|{0} workspaces"),
        ("start.noWorkshops",    "沒有工作區",                         "No workspaces"),
        ("start.notSetUp",       "還沒啟用 sforge",                    "sforge not set up"),
        ("start.machineChecking", "正在檢查這台電腦…",                 "Checking this computer…"),
        ("start.machineOk",      "這台電腦：Claude Code {0} · sforge {1} · git {2}", "This computer: Claude Code {0} · sforge {1} · git {2}"),
        ("start.machineProblems", "這台電腦有 {0} 項要處理，開啟資料夾後會列出來。", "This computer has {0} item to fix; open a folder to see it.|This computer has {0} items to fix; open a folder to see them."),

        // Environment check: page
        ("check.back",           "‹ 換資料夾",                         "‹ Change folder"),
        ("check.machine",        "這台電腦",                           "This computer"),
        ("check.machineNote",    "所有 repo 共用",                     "shared by every repository"),
        ("check.repo",           "這個 repo",                          "This repository"),
        ("check.checking",       "檢查中…",                            "Checking…"),
        ("check.summaryBlock",   "有 {0} 項要先解決（紅色），app 才能啟動 agent。", "{0} item must be fixed first (red) before the app can start agents.|{0} items must be fixed first (red) before the app can start agents."),
        ("check.summaryNeed",    "還有 {0} 項要處理。",                "{0} item left to fix.|{0} items left to fix."),
        ("check.summaryOk",      "都準備好了。",                       "Everything is ready."),
        ("check.recheck",        "重新檢查",                           "Check again"),
        ("check.enter",          "進入 {0}",                           "Enter {0}"),
        ("check.cliNotFound",    "找不到 sforge CLI。找過：{0}",       "No sforge CLI was found. Looked at: {0}"),
        ("check.cliTooOld",      "這個 sforge CLI（{0}）太舊，app 需要 0.3.0 以上。", "This sforge CLI ({0}) is too old; the app needs 0.3.0 or later."),
        ("check.cliFailed",      "sforge doctor 沒有回應：{0}",        "sforge doctor did not answer: {0}"),
        ("check.status.ok",      "正常",                               "OK"),
        ("check.status.need",    "要處理",                             "To fix"),
        ("check.status.block",   "要先解決",                           "Must fix first"),
        ("check.status.wait",    "等待中",                             "Waiting"),
        ("check.busy",           "處理中…",                            "Working…"),
        ("check.waitsFor",       "等「{0}」",                          "Waits for \"{0}\""),
        ("check.shared",         "和「{0}」一起處理",                  "Fixed together with \"{0}\""),
        ("check.copy",           "複製指令",                           "Copy commands"),
        ("check.openTerminal",   "開終端機執行",                       "Run in a terminal"),
        ("check.inTerminal",     "等你在終端機做完",                   "Waiting for you in the terminal"),
        ("check.output",         "執行結果：",                         "Output:"),
        ("check.failed",         "沒有成功：",                         "Did not work:"),
        ("check.cancel",         "取消",                               "Cancel"),
        ("check.confirm",        "確定",                               "Confirm"),
        ("check.confirmSetup",   "啟用",                               "Set up"),
        ("check.confirmReplace", "取代",                               "Replace"),
        ("check.setupExplain",   "啟用 sforge 會做這些事：\n• 這台電腦：設定 git hooks、記下 sforge.exe 的位置（只影響這個 clone）\n• 建立設定工作區 chore/sforge-setup，寫入 .sforge.json（base、main、remote、平台、語言）和 .gitignore（忽略 worktree 與 .sforge/）\n• 這兩個檔案之後送 PR 合進 base 分支，不會直接 commit 到 base 分支", "Setting up sforge does this:\n• This computer: installs the git hooks and records where sforge.exe is (this clone only)\n• Creates the setup workspace chore/sforge-setup and writes .sforge.json (base, main, remote, platform, languages) and .gitignore (ignores worktrees and .sforge/)\n• Both files reach the base branch through a pull request, never by a direct commit"),
        ("check.replaceHooks",   "core.hooksPath 目前是 {0}。git 只會執行一個 hooks 資料夾，取代後原本的 hook 不會再執行。要換成 sforge 的 hooks 嗎？", "core.hooksPath is {0} now. Git runs only one hooks folder, so its hooks stop running. Replace it with sforge's hooks?"),

        // Environment check: titles by doctor item id
        ("doctor.claude",        "Claude Code",                        "Claude Code"),
        ("doctor.plugin",        "sforge plugin",                      "sforge plugin"),
        ("doctor.cli",           "sforge CLI",                         "sforge CLI"),
        ("doctor.git",           "git",                                "git"),
        ("doctor.host-login.gh", "GitHub CLI（gh）登入",               "GitHub login (gh)"),
        ("doctor.host-login.glab", "GitLab CLI（glab）登入",           "GitLab login (glab)"),
        ("doctor.host-login.platform", "代管平台",                     "Hosting platform"),
        ("doctor.git-repo",      "git repo",                           "Git repository"),
        ("doctor.sforge-config", "這個 repo 的 sforge 設定",           "sforge settings of this repository"),
        ("doctor.git-hooks",     "這台電腦的 git hooks",               "Git hooks of this clone"),
        ("doctor.repo-cli",      "這個 clone 用的 sforge.exe",         "sforge.exe of this clone"),

        // Environment check: reasons by doctor item id
        ("why.claude",           "app 用 Claude Code 執行每個 agent；太舊的版本缺少 app 和 sforge 用到的選項。", "The app runs every agent with Claude Code; an older version lacks options the app and sforge use."),
        ("why.plugin",           "forge 的 skills、hooks 和 agents 都來自 sforge plugin。", "The forge skills, hooks, and agents come from the sforge plugin."),
        ("why.cli",              "skills 和 git hooks 執行 plugin 指定版本的 sforge CLI；其他版本讀寫工作區檔案的方式可能不同。", "The skills and git hooks run the sforge CLI that the plugin pins; another version may read or write the workspace files differently."),
        ("why.git",              "每個任務都是一個 git 分支，在自己的 worktree 裡進行。", "Every task is a git branch in its own worktree."),
        ("why.host-login",       "沒有登入，agent 就不能推送任務分支或開 PR。", "Without it the agent cannot push the task branch or open its pull request."),
        ("why.git-repo",         "sforge 只能用在 git repo。",          "sforge works on a git repository."),
        ("why.sforge-config",    "設定檔（.sforge.json）告訴 sforge base 分支、平台和 worktree 資料夾；沒有它就不能開始任務。", "The settings (.sforge.json) tell sforge the base branch, the platform, and the worktree folder; without them no task starts."),
        ("why.git-hooks",        "commit-msg hook 會擋下沒經過開發者同意就修改鎖定測試的 commit。", "The commit-msg hook stops commits that change locked tests without the developer's agreement."),
        ("why.repo-cli",         "app 和 git hooks 執行這個 clone 記錄的 sforge.exe；plugin 更新後舊路徑就不存在了。", "The app and the git hooks run the sforge.exe recorded in this clone; after a plugin update the old path is gone."),

        // Environment check: details built from the doctor's facts
        ("detail.claude.ok",     "{0}（需要 {1} 以上）",               "{0} (needs {1} or later)"),
        ("detail.plugin.ok",     "{0} {1}",                            "{0} {1}"),
        ("detail.cli.ok",        "{0}（plugin 指定 {1}）",             "{0} (the plugin pins {1})"),
        ("detail.host-login.ok", "已登入 {0}",                         "Logged in to {0}"),
        ("detail.sforge-config.ok", "base 分支上有 .sforge.json",      ".sforge.json is on the base branch"),
        ("detail.git-repo.block", "這個資料夾不在 git repo 裡",        "This folder is not inside a git repository"),
        ("detail.sforge-config.block", "還沒啟用 sforge（沒有 .sforge.json）", "sforge is not set up (no .sforge.json)"),
        ("detail.sforge-config.need", "設定在 {0}，等合併進 base 分支", "The settings wait in {0} for their merge into the base branch"),
        ("detail.git-hooks.notSet", "還沒設定 core.hooksPath：sforge 的 git hooks 不會執行", "core.hooksPath is not set: the sforge git hooks do not run"),
        ("detail.git-hooks.other", "core.hooksPath 目前是 {0}，sforge 會取代它", "core.hooksPath is {0}; sforge would replace it"),
        ("detail.git-hooks.old", "sforge 的 git hooks 缺少或是舊版",   "The sforge git hooks are missing or from an older version"),
        ("detail.repo-cli.none", "這個 clone 沒有記錄 sforge.exe",     "This clone records no sforge.exe"),
        ("detail.repo-cli.other", "記錄的是 {0}，不是 plugin 的 {1}",  "It records {0}, not the plugin's {1}"),

        // Environment check: fix buttons by doctor fix action
        ("fix.setup.enable",     "啟用 sforge…",                       "Set up sforge…"),
        ("fix.setup.machine",    "設定這台電腦",                       "Set up this computer"),
        ("fix.setup.replace",    "取代成 sforge 的 hooks",             "Replace with sforge's hooks"),
        ("fix.install-cli",      "安裝 CLI",                           "Install the CLI"),
        ("fix.enable-plugin",    "啟用 sforge plugin",                 "Enable the sforge plugin"),
        ("fix.open-setup-pr.github", "推送並開 PR",                    "Push and open the PR"),
        ("fix.open-setup-pr.gitlab", "推送並開 MR",                    "Push and open the MR"),
        ("fix.platform",         "在 .sforge.json 把 platform 設成 github、gitlab 或 none", "Set \"platform\" in .sforge.json to github, gitlab, or none"),

        // Top bar of the app
        ("top.environmentOk",    "環境正常",                           "Environment OK"),
        ("top.environmentNeed",  "{0} 項待處理",                       "{0} item to fix|{0} items to fix"),

        // Relative times
        ("time.justNow",         "剛剛",                               "just now"),
        ("time.minutes",         "{0} 分鐘前",                         "{0} minute ago|{0} minutes ago"),
        ("time.hours",           "{0} 小時前",                         "{0} hour ago|{0} hours ago"),
        ("time.days",            "{0} 天前",                           "{0} day ago|{0} days ago"),

        // Workspace list (screen B)
        ("workspaces.lead",      "這個 repo 所有還沒結束的工作區。",   "Every unfinished workspace of this repository."),
        ("workspaces.refresh",   "重新整理",                           "Refresh"),
        ("workspaces.refreshed", "{0}更新",                            "Updated {0}"),
        ("workspaces.refreshing", "正在更新…",                         "Updating…"),
        ("workspaces.loading",   "正在讀取工作區…",                    "Reading the workspaces…"),
        ("workspaces.empty",     "這個 repo 沒有還沒結束的工作區。在 Claude Code 裡用 /sforge:forge 開始一個任務。", "This repository has no unfinished workspace. Start a task with /sforge:forge in Claude Code."),
        ("workspaces.error",     "無法讀取工作區：{0}",                "The workspaces could not be read: {0}"),
        ("workspaces.terminal",  "終端機",                             "Terminal"),
        ("workspaces.updated",   "最後更新 {0}",                       "Last update {0}"),
        ("workspaces.state.waiting", "等你",                           "Waiting for you"),
        ("workspaces.state.running", "執行中",                         "Running"),
        ("workspaces.state.idle", "閒置",                              "Idle"),
    ];

    private static readonly FrozenDictionary<string, (string ZhTw, string En)> ByKey =
        Entries.ToFrozenDictionary(e => e.Key, e => (e.ZhTw, e.En), StringComparer.Ordinal);

    /// <summary>Every key of the table.</summary>
    public static IReadOnlyCollection<string> Keys => ByKey.Keys;

    /// <summary>The raw text of a key, plural forms included. Throws <see cref="KeyNotFoundException"/> for an unknown key.</summary>
    public static string Get(AppLocale locale, string key)
    {
        var entry = ByKey[key];
        return locale == AppLocale.TraditionalChinese ? entry.ZhTw : entry.En;
    }

    /// <summary>The text of a key with its arguments filled in and, for a plural, the form chosen by argument {0}.</summary>
    public static string Format(AppLocale locale, string key, params object[] args)
    {
        var text = Get(locale, key);
        var forms = text.Split('|');
        if (forms.Length > 1)
        {
            text = args.Length > 0 && IsOne(args[0]) ? forms[0] : forms[1];
        }

        return string.Format(locale.ToCulture(), text, args);
    }

    /// <summary>The whole table in one locale, key to raw text, as the web pages receive it.</summary>
    public static IReadOnlyDictionary<string, string> Table(AppLocale locale) =>
        ByKey.ToDictionary(e => e.Key, e => locale == AppLocale.TraditionalChinese ? e.Value.ZhTw : e.Value.En, StringComparer.Ordinal);

    private static bool IsOne(object value) => value switch
    {
        int i => i == 1,
        long l => l == 1,
        _ => false,
    };
}
