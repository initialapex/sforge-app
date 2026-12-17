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
        ("clipboard.failed",     "沒有複製成功：剪貼簿目前無法使用，請再按一次", "Not copied: the clipboard is not available. Try again."),

        // Start screen
        ("start.title",          "開啟一個 repo",                      "Open a repository"),
        ("start.lead",           "sforge 會檢查這台電腦和這個 repo 準備好了沒，缺什麼會告訴你怎麼補。", "sforge checks that this computer and the repository are ready, and tells you how to fix what is missing."),
        ("start.openFolder",     "開啟資料夾…",                        "Open folder…"),
        ("start.clone",          "從 remote clone…",                   "Clone from a remote…"),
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

        // Clone page
        ("clone.title",          "從 remote clone",                    "Clone from a remote"),
        ("clone.lead",           "貼上 repo 的位址，再選要放在這台電腦的哪裡。clone 完會接著做環境檢查。", "Paste the repository's address, then choose where it goes on this computer. The environment check runs after the clone."),
        ("clone.back",           "‹ 返回",                             "‹ Back"),
        ("clone.urlLabel",       "Repo 位址",                          "Repository address"),
        ("clone.urlHint",        "SSH（git@github.com:org/repo.git、ssh://…）或 HTTPS 都可以。", "SSH (git@github.com:org/repo.git, ssh://…) or HTTPS."),
        ("clone.urlParsed",      "{0} · {1} · {2}",                    "{0} · {1} · {2}"),
        ("clone.urlError",       "看不出是 git 位址。SSH 像 git@github.com:org/repo.git，HTTPS 像 https://github.com/org/repo.git", "This does not look like a git address. SSH looks like git@github.com:org/repo.git, HTTPS like https://github.com/org/repo.git"),
        ("clone.parentLabel",    "放在哪個資料夾底下",                 "Parent folder"),
        ("clone.parentHint",     "預設是上次 clone 的位置。",          "Defaults to where the last clone went."),
        ("clone.browse",         "瀏覽…",                              "Browse…"),
        ("clone.pickTitle",      "選擇要放 clone 的資料夾",            "Choose the folder for the clone"),
        ("clone.nameLabel",      "資料夾名稱",                         "Folder name"),
        ("clone.nameDefault",    "預設用 repo 的名稱。",               "Defaults to the repository's name."),
        ("clone.destination",    "會 clone 到 {0}",                    "Clones into {0}"),
        ("clone.nameInvalid",    "資料夾名稱不能有 {0}",               "A folder name cannot contain {0}"),
        ("clone.nameReserved",   "「{0}」是 Windows 保留的名稱",       "\"{0}\" is a name Windows reserves"),
        ("clone.nameTrailing",   "資料夾名稱不能以空白或句點結尾",     "A folder name cannot end with a space or a dot"),
        ("clone.exists",         "{0} 已經存在而且不是空的。換個名稱，或回開始畫面直接開啟那個資料夾。", "{0} exists and is not empty. Choose another name, or go back and open that folder."),
        ("clone.go",             "Clone",                              "Clone"),
        ("clone.cancel",         "取消",                               "Cancel"),
        ("clone.stop",           "取消 clone",                         "Cancel clone"),
        ("clone.connecting",     "連線 {0}…",                          "Connecting to {0}…"),
        ("clone.receiving",      "下載中 {0}%",                        "Downloading {0}%"),
        ("clone.receivingDetail", "Receiving objects {0}/{1}",         "Receiving objects {0}/{1}"),
        ("clone.downloaded",     "下載完成",                           "Download complete"),
        ("clone.checkingOut",    "取出檔案…",                          "Checking out files…"),
        ("clone.hostKeyTitle",   "第一次連 {0}",                       "First connection to {0}"),
        ("clone.hostKeyText",    "請把下面的主機指紋和公司公布的指紋比對，一樣才信任；信任後會寫進 ~/.ssh/known_hosts，之後不會再問。", "Compare the host fingerprint below with the one your company publishes and trust it only if they match; it is then written to ~/.ssh/known_hosts and not asked again."),
        ("clone.keyType",        "（{0}）",                            "({0})"),
        ("clone.trust",         "指紋一樣，信任並繼續",               "Fingerprints match, trust and continue"),
        ("clone.hostChangedTitle", "{0} 的主機金鑰變了",               "The host key of {0} has changed"),
        ("clone.hostChangedText", "這台電腦記錄的 {0} 金鑰和主機現在給的不一樣（REMOTE HOST IDENTIFICATION HAS CHANGED）。可能有人攔截連線，也可能是主機換了金鑰；請先問管理者。app 不會替你換掉記錄的金鑰。現在的指紋：", "The key this computer recorded for {0} differs from the one the host gives now (REMOTE HOST IDENTIFICATION HAS CHANGED). Someone may be intercepting the connection, or the host changed its key; ask your administrator first. The app does not replace the recorded key for you. The fingerprint now:"),
        ("clone.useHttps",       "改用 HTTPS 位址",                    "Use the HTTPS address"),
        ("clone.authTitle",      "SSH 驗證失敗",                       "SSH sign-in failed"),
        ("clone.authText",       "{0} 回覆 Permission denied (publickey)：這台電腦的 SSH 金鑰沒有加到你在 {0} 的帳號，或 ssh-agent 沒有載入金鑰。金鑰由你自己設定，app 不經手。", "{0} answered Permission denied (publickey): this computer's SSH key is not added to your account on {0}, or ssh-agent has not loaded it. You set up the key yourself; the app does not handle it."),
        ("clone.copy",           "複製指令",                           "Copy command"),
        ("clone.openTerminal",   "開終端機測試",                       "Test in a terminal"),
        ("clone.retry",          "重試",                               "Retry"),
        ("clone.failed",         "clone 沒有成功：",                   "The clone did not succeed:"),
        ("clone.copied",         "已複製指令",                         "Command copied"),
        ("clone.switchedHttps",  "已改成 HTTPS 位址；登入會由 Git Credential Manager 的視窗處理", "Switched to the HTTPS address; Git Credential Manager's window handles the sign-in"),
        ("clone.canceled",       "已取消，下載到一半的資料夾會刪掉",   "Canceled; the half-downloaded folder is removed"),
        ("clone.leftover",       "{0} 沒能刪掉，請自己刪除。",         "{0} could not be removed; delete it yourself."),
        ("clone.checkNote",      "剛 clone · 目前分支 {0}（remote 的預設分支）· origin = {1}", "Just cloned · branch {0} (the remote's default) · origin = {1}"),
        ("clone.checkNoteNoBranch", "剛 clone · origin = {0}",         "Just cloned · origin = {0}"),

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
        ("check.copied",         "已複製指令",                         "Commands copied"),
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
        ("workspaces.state.failed", "已停止（錯誤）",                  "Stopped (error)"),
        ("workspaces.badge.decide", "{0} 待決定",                      "{0} to decide"),
        ("workspaces.badge.permission", "{0} 權限確認",                "{0} permission request|{0} permission requests"),
        ("workspaces.badge.verify", "{0} 要驗收",                      "{0} to check"),
        ("workspaces.badge.merged", "已合併",                          "Merged"),

        // Inbox (screen C) and its rail count
        ("nav.inboxPending",     "收件匣，{0} 件待處理",               "Inbox, {0} item waiting|Inbox, {0} items waiting"),
        ("inbox.lead",           "要你處理的事，最急的在最上面。處理完就會消失。", "What needs you, most urgent first. Each item goes once it is handled."),
        ("inbox.loading",        "正在讀取…",                          "Reading…"),
        ("inbox.empty",          "沒有要你處理的事。agent 有需要時會出現在這裡。", "Nothing needs you. When an agent needs you, it shows up here."),
        ("inbox.section.stops",  "agent 停下來了",                     "Agent stopped"),
        ("inbox.section.decide", "要你決定",                           "Needs your decision"),
        ("inbox.section.verify", "要你驗收",                           "Needs your check"),
        ("inbox.section.close",  "可以收尾",                           "Ready to close"),
        ("inbox.permission.risky", "有風險的指令，等你允許",           "Risky command, waiting for your permission"),
        ("inbox.permission.normal", "等你允許",                        "Waiting for your permission"),
        ("inbox.permission.reason", "sforge guard：{0}",               "sforge guard: {0}"),
        ("inbox.permission.allowOnce", "允許一次",                     "Allow once"),
        ("inbox.permission.allowAnyway", "仍要允許一次",               "Allow once anyway"),
        ("inbox.permission.deny", "拒絕…",                             "Deny…"),
        ("inbox.permission.denyPlaceholder", "拒絕原因（選填，會告訴 agent）", "Reason (optional, the agent reads it)"),
        ("inbox.permission.denyCancel", "取消",                        "Cancel"),
        ("inbox.permission.denyConfirm", "確定拒絕",                   "Deny"),
        ("inbox.failed.title",   "執行失敗",                           "Run failed"),
        ("inbox.failed.detail",  "agent 的工作階段意外結束（exit code {0}）。", "The agent's session ended unexpectedly (exit code {0})."),
        ("inbox.failed.log",     "看記錄",                             "Show log"),
        ("inbox.failed.dismiss", "不用處理",                           "Dismiss"),
        ("inbox.failed.restart", "重新啟動 agent",                     "Restart agent"),
        ("inbox.terminal.title", "agent 在終端機等你",                 "An agent waits for you in a terminal"),
        ("inbox.terminal.text",  "這個 session 是在終端機啟動的，app 不知道它在等什麼，也不能替它回答。請到那個終端機回應。", "This session was started in a terminal: the app does not know what it waits for and cannot answer for it. Answer in that terminal."),
        ("inbox.terminal.openFolder", "開啟工作區資料夾",              "Open the workspace folder"),
        ("inbox.decide.count",   "{0} 題等你決定",                     "{0} question waits for you|{0} questions wait for you"),
        ("inbox.card.recommend", "建議",                               "Recommended"),
        ("inbox.card.other",     "其他",                               "Other"),
        ("inbox.card.why",       "理由：{0}",                          "Why: {0}"),
        ("inbox.card.picked",    "已選，待送出",                       "Picked, not sent yet"),
        ("inbox.card.sent",      "已送出",                             "Sent"),
        ("inbox.send",           "送出回答（{0}）",                    "Send answers ({0})"),
        ("inbox.sending",        "送出中…",                            "Sending…"),
        ("inbox.sent",           "已送出 {0}",                         "Sent {0}"),
        ("inbox.sent.toast",     "已送出給 agent",                     "Sent to the agent"),
        ("inbox.sent.openChat",  "看對話",                             "Show conversation"),
        ("inbox.send.error",     "無法送出：{0}",                      "Could not send: {0}"),
        ("inbox.send.noAnswer",  "agent 沒有收到訊息",                 "The agent did not get the message"),
        ("inbox.send.line",      "- {0}（{1}）：{2}",                  "- {0} ({1}): {2}"),
        ("inbox.readOnly.text",  "這個工作區的 agent 在終端機或 Claude Code Desktop 執行，請到那裡回答。", "This workspace's agent runs in a terminal or Claude Code Desktop. Answer there."),
        ("inbox.confirm.send",   "仍要送出",                           "Send anyway"),
        ("inbox.copy.header",    "我對 {0} 的 Open 問題的回答（請寫進 Decisions，by: developer）：", "My answers to the Open questions of {0} (write them in Decisions, by: developer):"),
        ("inbox.verify.text",    "還有 {0} 個 case 要你手動檢查：{1}", "{0} case left for you to check by hand: {1}|{0} cases left for you to check by hand: {1}"),
        ("inbox.close.title",    "已合併 可以收尾",                    "Merged, ready to close"),
        ("inbox.close.text",     "分支已合併進 {0}。收尾會執行 sforge close。", "The branch is merged into {0}. Closing runs sforge close."),
        ("inbox.close.button",   "收尾",                               "Close"),
        ("inbox.close.confirmText", "收尾會刪除這個工作區的 worktree 和本機分支（分支已合併，程式碼不會遺失）。", "Closing deletes this workspace's worktree and local branch (the branch is merged, so no code is lost)."),
        ("inbox.close.cancel",   "取消",                               "Cancel"),
        ("inbox.close.confirm",  "確定收尾",                           "Close it"),
        ("inbox.close.error",    "無法收尾：{0}",                      "Could not close: {0}"),
        ("inbox.close.done",     "已收尾 {0}",                         "Closed {0}"),
        ("inbox.close.baseUnknown", "基礎分支",                        "the base branch"),
        ("inbox.permission.tool", "agent 想執行 {0}：",                "The agent wants to run {0}:"),
        ("inbox.failed.restartError", "無法重新啟動 agent：{0}",       "The agent could not be restarted: {0}"),
        ("inbox.card.waiting",   "等你決定",                           "To decide"),
        ("inbox.card.otherPlaceholder", "寫下你的答案",                "Write your answer"),
        ("inbox.verify.separator", "、",                               ", "),

        ("workspaces.open",      "開啟",                               "Open"),
        ("workspaces.chat",      "對話",                               "Chat"),

        // Workspace detail (screen D): header and tabs. Req section names stay English in both languages (APP-14).
        ("wsDetail.back",        "‹ 工作區",                           "‹ Workspaces"),
        ("wsDetail.openFolder",  "開啟資料夾",                         "Open folder"),
        ("wsDetail.openTerminal", "開終端機",                          "Open terminal"),
        ("wsDetail.tab.summary", "概要",                               "Summary"),
        ("wsDetail.tab.spec",    "規格",                               "Spec"),
        ("wsDetail.tab.checks",  "驗收",                               "Checks"),
        ("wsDetail.badge.open",  "{0} 待決定",                         "{0} open question|{0} open questions"),
        ("wsDetail.badge.waiting", "{0} 等你檢查",                     "{0} to check|{0} to check"),
        ("wsDetail.badge.failed", "{0} 未通過",                        "{0} failed|{0} failed"),
        ("wsDetail.loading",     "正在讀取工作區內容…",                "Reading the workspace…"),
        ("wsDetail.error",       "無法讀取工作區內容：{0}",            "The workspace could not be read: {0}"),
        ("wsDetail.gone",        "這個工作區已經結束（不在 sforge list 裡）", "This workspace has ended (sforge list no longer shows it)"),

        // Workspace detail: 放棄 and its confirmation (abandon-mockup)
        ("detail.abandon",       "放棄",                               "Abandon"),
        ("detail.abandon.title", "放棄「{0}」？",                      "Abandon “{0}”?"),
        ("detail.abandon.text",  "放棄會刪除這個工作區的 worktree 和本機分支。還沒合併的工作會遺失，無法復原。", "Abandoning deletes this workspace's worktree and local branch. Work that is not merged is lost and cannot be restored."),
        ("detail.abandon.reading", "正在檢查會遺失哪些 commit…",       "Checking which commits would be lost…"),
        ("detail.abandon.noCommits", "沒有會遺失的 commit：分支上的 commit 都已經在 {0} 裡。", "No commits would be lost: every commit of the branch is already in {0}."),
        ("detail.abandon.commitCount", "會遺失 {0} 個 commit",         "{0} commit would be lost|{0} commits would be lost"),
        ("detail.abandon.uncommitted", "另有 {0} 個檔案的修改還沒 commit，也會遺失。", "{0} file has changes that are not committed; they are lost too.|{0} files have changes that are not committed; they are lost too."),
        ("detail.abandon.readError", "無法檢查會遺失哪些 commit：{0}。沒有這份清單就不能放棄；可以重試，或在終端機執行 sforge abandon。", "Could not check which commits would be lost: {0}. Without that list the app cannot abandon; retry, or run sforge abandon in a terminal."),
        ("detail.abandon.agentNote", "這個工作區有 app 的 agent 對話，放棄前會先停止它。", "The app's agent session in this workspace is stopped before abandoning."),
        ("detail.abandon.terminalWorking", "終端機裡的 agent 正在這個工作區工作。app 不會停止它；先在終端機結束它，否則刪除資料夾可能失敗，或它之後會寫進已刪除的資料夾。", "A terminal's agent is working in this workspace. The app does not stop it; end it in the terminal first, or the folder delete may fail, or the agent writes into a deleted folder."),
        ("detail.abandon.terminalWaiting", "終端機裡的 agent 正在這個工作區等你回覆。app 不會停止它；先在終端機結束它，否則刪除資料夾可能失敗，或它之後會寫進已刪除的資料夾。", "A terminal's agent is waiting for you in this workspace. The app does not stop it; end it in the terminal first, or the folder delete may fail, or the agent writes into a deleted folder."),
        ("detail.abandon.reason", "原因（選填）",                       "Reason (optional)"),
        ("detail.abandon.reasonHelp", "填寫時，會先把這個任務連同原因封存再刪除；留空就不封存任何紀錄。", "With a reason, the task is archived with it before the delete; left empty, nothing is archived."),
        ("detail.abandon.busy",  "正在放棄…（停止 agent、封存、刪除 worktree 和分支）", "Abandoning… (stopping the agent, archiving, deleting the worktree and branch)"),
        ("detail.abandon.busyNoReason", "正在放棄…（停止 agent、刪除 worktree 和分支）", "Abandoning… (stopping the agent, deleting the worktree and branch)"),
        ("detail.abandon.error", "無法放棄：{0}。關閉使用這個資料夾的程式後再試一次。", "Could not abandon: {0}. Close the programs that use this folder, then try again."),
        ("detail.abandon.cancel", "取消",                              "Cancel"),
        ("detail.abandon.retry", "重試",                               "Retry"),
        ("detail.abandon.confirm", "放棄工作區",                       "Abandon workspace"),
        ("detail.abandon.done",  "已放棄 {0}",                         "Abandoned {0}"),

        // Workspace detail: summary tab
        ("wsSummary.now",        "現在",                               "Now"),
        ("wsSummary.now.terminalWaiting", "agent 在終端機等你回覆，請回到終端機", "The agent is waiting for your reply in its terminal. Go back to the terminal."),
        ("wsSummary.now.open",   "等你決定 {0} 項",                    "{0} question waits for your decision|{0} questions wait for your decision"),
        ("wsSummary.now.goToSpec", "到規格",                           "Go to Spec"),
        ("wsSummary.now.manual", "等你手動檢查 {0} 個 case",           "{0} case waits for your check|{0} cases wait for your check"),
        ("wsSummary.now.startChecks", "開始驗收",                      "Start checking"),
        ("wsSummary.now.running", "agent 正在工作（終端機）",          "The agent is working (terminal)"),
        ("wsSummary.now.idle",   "agent 閒置中，沒有等你的事",         "The agent is idle; nothing waits for you"),
        ("wsSummary.now.permission", "agent 等你允許：{0}",                "The agent waits for your permission: {0}"),
        ("wsSummary.now.goToChat", "到對話處理",                         "Go to the chat"),
        ("wsSummary.now.working", "agent 正在工作",                     "The agent is working"),
        ("wsSummary.now.failed", "agent 意外結束了，等你處理",          "The agent ended unexpectedly and waits for you"),
        ("wsSummary.now.showChat", "看對話",                             "Show the chat"),
        ("wsSummary.goal",       "目標",                               "Goal"),
        ("wsSummary.numbers",    "數字",                               "Numbers"),
        ("wsSummary.progress",   "Progress",                           "Progress"),
        ("wsSummary.decisions",  "Decisions",                          "Decisions"),
        ("wsSummary.open",       "待決定",                             "Open questions"),
        ("wsSummary.passed",     "驗收 case 通過",                     "Cases passed"),

        // Workspace detail: spec tab (read-only in v0.1)
        ("wsSpec.goal",          "Goal",                               "Goal"),
        ("wsSpec.open",          "Open",                               "Open"),
        ("wsSpec.decisions",     "Decisions",                          "Decisions"),
        ("wsSpec.acceptance",    "Acceptance",                         "Acceptance"),
        ("wsSpec.recommended",   "建議",                               "Recommended"),
        ("wsSpec.locked",        "等「{0}」回答後才能決定",            "Waits for \"{0}\" to be answered"),
        ("wsSpec.why",           "理由",                               "Why"),

        // Workspace detail: checks tab (read-only in v0.1)
        ("wsChecks.manual",      "手動",                               "Manual"),
        ("wsChecks.auto",        "自動",                               "Automatic"),
        ("wsChecks.hint",        "現在是 {0} 階段：自動 case 是最近一次執行的結果，手動 case 到 verify 階段才會請你檢查。", "Phase {0}: automatic cases show their latest run; manual cases are checked in phase verify."),
        ("wsChecks.given",       "given",                              "given"),
        ("wsChecks.result.pass", "通過",                               "Passed"),
        ("wsChecks.result.fail", "未通過",                             "Failed"),
        ("wsChecks.result.inconclusive", "無法判定",                   "Inconclusive"),
        ("wsChecks.result.notRun", "還沒執行",                         "Not run"),
        ("wsChecks.result.later", "驗證階段才檢查",                    "Checked in phase verify"),
        ("wsChecks.result.waiting", "等你檢查",                        "Waiting for your check"),
        ("wsChecks.result.old",  "舊結果 · {0}",                       "Old result · {0}"),
        ("wsChecks.by",          "{0} · {1}",                          "{0} · {1}"),

        // Title bar buttons: Windows' own words
        ("titleBar.minimize",    "最小化",                             "Minimize"),
        ("titleBar.maximize",    "最大化",                             "Maximize"),
        ("titleBar.restore",     "向下還原",                           "Restore Down"),
        ("titleBar.close",       "關閉",                               "Close"),
        ("titleBar.windowTitle", "{0} - {1}",                          "{0} - {1}"),

        // Menu of the repository button on the title bar
        ("repoMenu.header",      "完整路徑",                           "Full path"),
        ("repoMenu.copyPath",    "複製路徑",                           "Copy path"),
        ("repoMenu.copied",      "已複製路徑",                         "Path copied"),
        ("repoMenu.openExplorer", "在檔案總管開啟",                    "Open in File Explorer"),
        ("repoMenu.openTerminal", "在這裡開終端機",                    "Open terminal here"),
        ("repoMenu.changeFolder", "換資料夾…",                         "Change folder…"),

        // The conversation in the chat panel; the page reads some of these itself (src/Sforge.App.Web/chat).
        ("chat.none",            "打開一個工作區就會在這裡看到它的 agent 對話", "Open a workspace to see the conversation of its agent here"),
        ("chat.notStarted",      "lead 還沒啟動。",                    "The lead has not started."),
        ("chat.gone",            "這個工作區已經結束（不在 sforge list 裡）", "This workspace has ended (it is not in sforge list)"),
        ("chat.terminalWarning", "終端機裡已有 agent 在這個工作區工作，再啟動一個會兩個同時改檔案。", "An agent in a terminal already works in this workspace. If you start another one, both change the files at the same time."),
        ("chat.confirm.question", "終端機裡已有 agent 在這個工作區工作，仍要再啟動一個？", "An agent in a terminal already works in this workspace. Start another one?"),
        ("chat.confirm.yes",     "仍要啟動",                           "Start anyway"),
        ("chat.confirm.no",      "取消",                               "Cancel"),
        ("chat.start",           "啟動",                               "Start"),
        ("chat.send",            "送出",                               "Send"),
        ("chat.stop",            "停止",                               "Stop"),
        ("chat.composer.label",  "給 agent 的訊息",                    "Message to the agent"),
        ("chat.composer.hint",   "Ctrl+Enter 送出 · lead · headless session", "Ctrl+Enter sends · lead · headless session"),
        ("chat.composer.placeholder", "給 lead 的訊息",                     "Message to the lead"),
        ("chat.composer.working", "agent 正在工作，訊息會在它這一步做完後送到", "The agent is working; it gets the message after its current step"),
        ("chat.who",             "agent",                              "agent"),
        ("chat.role.lead",       "lead",                               "lead"),
        ("chat.typing",          "agent 正在工作…",                    "The agent is working…"),
        ("chat.toolOutput",      "輸出",                               "Output"),
        ("chat.tool.running",    "執行中",                             "Running"),
        ("chat.tool.done",       "完成",                               "Done"),
        ("chat.tool.failed",     "失敗",                               "Failed"),
        ("chat.state.none",      "未啟動",                             "Not started"),
        ("chat.state.working",   "執行中",                             "Working"),
        ("chat.state.waiting",   "等你",                               "Waiting for you"),
        ("chat.state.idle",      "閒置",                               "Idle"),
        ("chat.state.failed",    "失敗",                               "Failed"),
        ("chat.turn.end",        "這一輪結束",                         "Turn ended"),
        ("chat.turn.interrupted", "你停止了這一輪",                     "You stopped this turn"),
        ("chat.turn.failed",     "這一輪因為錯誤結束。",               "This turn ended with an error."),
        ("chat.permission.allowed", "你允許了這次執行",                   "You allowed this run"),
        ("chat.permission.denied", "你拒絕了：{0}",                      "You denied it: {0}"),
        ("chat.permission.noReason", "（沒寫原因）",                       "(no reason given)"),
        ("chat.permission.withdrawn", "這個請求已取消",                     "This request was withdrawn"),
        ("chat.startFailed",     "無法啟動 agent：{0}",                "The agent could not start: {0}"),

        // The sessions page under 對話.
        ("sessions.empty",       "app 還沒有啟動過 agent。從工作區列的「對話」啟動。", "The app has not started an agent yet. Start one with Chat on a workspace row."),

        // The chat list of the 對話 page (chat-page-layout).
        ("chats.new",            "新對話",                             "New chat"),
        ("chats.search",         "搜尋對話（Ctrl+F）",                 "Search chats (Ctrl+F)"),
        ("chats.empty",          "還沒有對話。在右邊寫下要做的事，按 Ctrl+Enter 開始。", "No chats yet. Write what to do on the right and press Ctrl+Enter to start."),
        ("chats.noMatch",        "沒有符合「{0}」的對話。",            "No chat matches \"{0}\"."),
        ("chats.clearSearch",    "清除搜尋",                           "Clear search"),
        ("chats.draft",          "尚未送出",                           "Not sent yet"),
        ("chats.waiting",        "等你允許",                           "Waiting for your permission"),
        ("chats.readOnly",       "只能閱讀",                           "Read only"),
        ("chats.delete",         "刪除",                               "Delete"),
        ("chats.delete.cancel",  "取消",                               "Cancel"),
        ("chats.delete.question", "刪除「{0}」？",                     "Delete \"{0}\"?"),
        ("chats.delete.note",    "對話內容會從 app 移除，不能復原。",  "The conversation is removed from the app. This cannot be undone."),
        ("chats.delete.running", "這段對話還在執行，刪除會先停止它。", "This chat is still running; deleting it stops it first."),

        // The conversation of the 對話 page; the page reads these itself (src/Sforge.App.Web/chat).
        ("chat.new.title",       "要做什麼？",                         "What should be done?"),
        ("chat.new.intro",       "寫下要做的事或想問的問題。要改程式時，agent 會自己開一個工作區；問題、分析、review 就留在這段對話。", "Write what to do or what to ask. When the code must change, the agent opens a workspace itself; questions, analyses and reviews stay in this chat."),
        ("chat.new.hint",        "Ctrl+Enter 送出 · 在 {0} 的主目錄執行", "Ctrl+Enter sends · runs in the main folder of {0}"),
        ("chat.workspace.opened", "已開工作區",                        "Workspace opened"),
        ("chat.workspace.go",    "到工作區",                           "Go to workspace"),
        ("chat.retry",           "再試一次",                           "Try again"),
        ("chat.readOnly.note",   "Claude Code 已清掉這段對話的記錄（超過保留天數），只能閱讀，不能接續。", "Claude Code has removed the record of this chat (older than its retention period). It can be read but not continued."),
        ("chat.readOnly.new",    "開新對話",                           "Start a new chat"),
        ("chat.new.placeholder", "例如：工作區清單加上依類型篩選",     "For example: filter the workspace list by type"),
        ("chat.page.hint",       "Ctrl+Enter 送出",                    "Ctrl+Enter sends"),
        ("chats.delete.tip",     "刪除對話（Delete）",                 "Delete the chat (Delete)"),

        // Closing the app while agents work.
        ("close.question",       "還有 {0} 個 agent 正在工作",         "{0} agent is still working|{0} agents are still working"),
        ("close.stop",           "停止並關閉",                         "Stop and close"),
        ("close.cancel",         "取消",                               "Cancel"),

        // The language button on the title bar and its menu; each language is named in itself (language-names).
        ("language.name.zhTW",   "繁體中文",                           "繁體中文"),
        ("language.name.en",     "English",                            "English"),
        ("language.short.zhTW",  "中文",                               "中文"),
        ("language.short.en",    "EN",                                 "EN"),
        ("language.button",      "介面語言：{0}",                      "UI language: {0}"),
        ("language.header",      "介面語言",                           "UI language"),
        ("language.system",      "跟隨 Windows",                       "Follow Windows"),
        ("language.systemNow",   "目前是 {0}",                         "Currently {0}"),
        ("language.notePending", "已儲存，下次啟動時套用。",           "Saved. It applies at the next launch."),
        ("language.noteOption",  "這次啟動用 --locale {0} 固定語言，這裡的選擇從下次啟動開始。", "This run is fixed to {0} by --locale; the choice here applies from the next launch."),
        ("language.savedRestart", "介面語言改成 {0}，下次啟動時套用。", "UI language set to {0}. It applies at the next launch."),
        ("language.saved",       "已儲存介面語言設定。",               "UI language setting saved."),
        ("language.restartNow",  "立即重新啟動",                       "Restart now"),
        ("language.saveFailed",  "沒有儲存介面語言：{0}",              "The UI language was not saved: {0}"),

        // Restart now while claude sessions the app started are running.
        ("restart.title",        "重新啟動 app？",                     "Restart the app?"),
        ("restart.question",     "app 啟動的 {0} 個 claude session 會停止，正在產生的回覆會中斷。", "The {0} claude session the app started will stop; a reply in progress is cut off.|The {0} claude sessions the app started will stop; a reply in progress is cut off."),
        ("restart.terminal",     "在終端機啟動的 session 不受影響。",  "Sessions started in a terminal are not affected."),
        ("restart.confirm",      "停止並重新啟動",                     "Stop and restart"),
        ("restart.cancel",       "取消",                               "Cancel"),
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
