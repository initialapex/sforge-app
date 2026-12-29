# Windows notices, the count outside the window, and one app per folder

- **A notice** comes about 2 s after a workspace, or a chat without one, begins to wait or fails, with its name and the question
  or its kind; never a command. Not for what the main window, in front, shows already; not for what waited before the
  start, a restore or a switch of the group; not for a merged branch. Only the open group, or the open repository, is followed.
- Each workspace has at most one: a new matter replaces it, and it goes when the matter is handled anywhere, the group
  changes, or the app ends. What begins within 2 s shares one notice (`{0} 個工作區在等你`), which then follows quietly.
- **An agent that stopped without asking** (停下來了) is told once, after 60 s without activity, and only while the main window
  is not in front, whatever its page shows. It is not counted as waiting; a shared notice then says `在等你或停下來了`.
- **The click** opens the item beside the workspace list, as its row does, with the focus on the card's title, else on the page's, so Enter sends
  nothing. A shared notice opens the workspace list. The Snackbar says 這題已處理 for a handled matter, that no answer is
  needed for a prompt of an app that was killed, and 這個工作區已結束. A group being edited stays, with a message.
- **The count** of the waiting rows is on the tray icon (9+ above 9), in its tooltip (`sforge：3 件等你`) and on the taskbar button.
- **The tray menu** has 暫停通知 (until unchecked or the next start) and 通知只顯示工作區名稱 (kept).
- **One app per data folder**: a second start hands `--repo` or `--group` to the first and exits. A newer version first asks
  whether to end the older one, and says how many agents stop.
- **An app before 0.6.0** on the same data folder has no pipe: the start finds it in the process list and asks the same way, 2 s
  later, with the number of open conversations (it cannot tell how many agents work). 取消 ends the new app; 結束舊版 asks every
  such app to end as at a Windows sign-out, never by force. A process whose command line cannot be read is not asked about.

Behind it: `WaitingMatters` tells the matters apart, `WaitingNotices` decides, `WindowsNotices` shows, `NoticeIdentity`
registers the data folder in `HKCU\Software\Classes\AppUserModelId` (value `SforgeDataFolder`) and its COM class;
`WaitingCount` counts; `AppInstance` keeps one app; `OlderApps` finds those without its pipe. A start removes the registrations whose data folder is gone.

## Drive

- Fixture: [scripts/waiting-fixture.ps1](../scripts/waiting-fixture.ps1). A new `### slug` with question, options, recommend and why
  under `## Open` of a workspace's `.sforge/req.md` begins a wait.
- Close the main window (`TitleBarClose`) to put it in the tray. Click a notice with
  `powershell -NoProfile -File .claude\skills\verify-sforge-app\scripts\click-notice.ps1 -Text <part of its text>`.
  Use a text of this run only: the developer's own notices are in the same place.
- "Never takes the focus" needs the foreground process recorded before the notice, and again before the click.
- Two apps at once need two data folders. Kill only the process ids this run started.
- For an app before 0.6.0, start the exe of `%USERPROFILE%\.sforge\app\versions\0.5.0` with a `--data-dir` of this run. Never start a
  new build on the default data folder: it would ask to end the developer's own older app.
- Afterwards delete the data folders of the run and start the app once with another one: it removes their registrations.

## Cases

### waiting-notice.new-wait / waiting-notice.new-matter / waiting-notice.visible / waiting-notice.no-backfill / waiting-notice.withdraw / waiting-notice.merged / waiting-notice.quiet-stop / waiting-notice.click-target / waiting-notice.click-stale / waiting-notice.close-ready / waiting-notice.exit / single-instance.handover / single-instance.old-version / older-app.detect / older-app.ignore / older-app.end / older-app.keep / older-app.no-end / older-app.conversations / waiting-count.source / waiting-count.tray-icon / tray-menu.notice-options / tray-menu.existing-notices  [auto]

### waiting-notice.live-click  [agent]
- Main window in the tray; a workspace begins to wait -> a notice, the foreground process is the same; click it -> the main window
  in front on that card, the focus on its title; Enter -> no answer is sent.

### waiting-notice.live-after-exit  [agent]
- Kill the app after a notice; click it -> the app starts on the group or repository and that workspace. Again, but start the
  app before the click -> that process takes it; no second one stays.

### waiting-notice.live-two-folders  [agent]
- Two apps on two data folders; the notice of the later one -> its click is handled there only. Delete one folder, start the other
  app again -> the registration of the first is gone.

### single-instance.live  [agent]
- In the tray, start again with the same folder and `--repo` -> one process, in front, on that repository. 立即重新啟動 -> a new
  process, the old one gone. Kill it and start -> it opens.

### single-instance.live-old-version  [agent]
- Two builds of different versions on one folder, the older in the tray; start the newer and agree -> the older ends, the newer
  opens the repository.

### older-app.live-end  [agent]
- 0.3.0 and 0.5.0 on one folder, 0.5.0 in the tray with an agent at work; start the new build -> `OlderVersionDialog` with 1
  conversation, no main window. `OlderVersionEnd` -> both exit with 0, their claude ends, the new app opens.

### older-app.live-keep  [agent]
- 0.5.0 on the folder; start the new build, `OlderVersionCancel` -> the new one exits with 0, 0.5.0 still runs.

### older-app.live-ignore  [agent]
- 0.5.0 on another folder, permission tools of other apps running -> the new build opens without the question.

### waiting-count.live-taskbar  [agent]
- Three rows wait -> 3 on the taskbar button. To the tray, handle one, open -> 2.

### tray-menu.look  [manual]
- The developer: right-click the tray icon -> 暫停通知 and 通知只顯示工作區名稱 with their check marks; the number on the icon is
  readable at the display's scaling.
