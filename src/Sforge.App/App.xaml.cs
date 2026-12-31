using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sforge.App.Core;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Clone;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Instance;
using Sforge.App.Core.Issues;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;
using Sforge.App.Core.Messages;
using Sforge.App.Core.Notes;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Review;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Sketches;
using Sforge.App.Core.Theming;
using Sforge.App.Services;
using Sforge.App.Services.Ui;
using Sforge.App.Services.Web;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using Sforge.App.Views.Markdown;
using Sforge.App.Views.QuickNotes;
using Sforge.App.Views.Web;

namespace Sforge.App;

/// <summary>Composition root: the Generic Host creates every service, ViewModel, and the main window.</summary>
public partial class App : Application
{
    // How long the end of the app waits for the verdicts of the manual checks: longer than one hung sforge.exe.
    private static readonly TimeSpan ChecksWait = TimeSpan.FromSeconds(35);

    private IHost? _host;
    private QuickNoteWindows? _quickNoteWindows;
    private AppInstance? _instance;

    // Done once the window shows and has opened what this start asked for: only then it can open something else.
    private readonly TaskCompletionSource _ready = new();

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // The app lives in the tray: closing the main window hides it, and only 結束 (or an error below) ends the app.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        AppOptions options;
        try
        {
            options = AppOptions.Parse(e.Args, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }
        catch (ArgumentException ex)
        {
            // A WinExe has no console to print to: show the bad start-up argument, then exit with code 2.
            MessageBox.Show(ex.Message, "sforge-app", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(2);
            return;
        }

        // Before anything reads or writes the data folder: another app may have it (single-instance decision).
        if (!await ClaimDataFolderAsync(options))
        {
            return;
        }

        _host = BuildHost(options, Dispatcher);

        // The pictures that a run left without sending them (screenshot-files); this one is the only app in the folder now.
        _ = Task.Run(_host.Services.GetRequiredService<AttachmentStore>().ClearDrafts);

        // The hub takes SynchronizationContext.Current when it is created: create it here, on the UI thread, before
        // anything else can resolve it from another thread.
        _host.Services.GetRequiredService<ForgeHub>();
        await _host.StartAsync();

        // Permission prompts of the claude sessions this app starts arrive on this pipe (APP-22). AgentSessions
        // subscribes to the broker when it is created: create it first, so every prompt reaches the hub. It also
        // opens the tasks that those sessions ask the broker for (open_task); it needs the broker, so it is given here.
        var sessions = _host.Services.GetRequiredService<AgentSessions>();
        var broker = _host.Services.GetRequiredService<PermissionBroker>();
        broker.Tasks = sessions;
        broker.Start();

        // Sends the answers of questions, whichever page they were picked on (countdown-owner). Created here, on the UI
        // thread, so its timers run there.
        _host.Services.GetRequiredService<QuestionDesk>();

        // Answers a PR card once the merge check sees the merge (auto-answer-on-merge). Created here, on the UI
        // thread, so its answers are posted there after the hub change that triggered them.
        _host.Services.GetRequiredService<MergeAnswerer>();

        // Restores a repository's conversations after its first list, so it must see that list.
        _host.Services.GetRequiredService<SessionHistory>();

        // Follows from the first read on since when each question waits (question-start).
        _host.Services.GetRequiredService<WaitStarts>();

        // Reads the transcripts of the terminal's sessions after every list and every few seconds (terminal-sessions).
        _host.Services.GetRequiredService<TerminalSubagentSource>();

        // The conversations of those sessions, for the stage (role-data).
        _host.Services.GetRequiredService<TranscriptSource>();

        // Stops the claudes that nobody has used for a while (idle-time).
        _host.Services.GetRequiredService<IdleStopper>();

        // The copies of repositories that are in no group any more go in the background (reference-copy).
        var groups = _host.Services.GetRequiredService<IGroupStore>();
        var copies = _host.Services.GetRequiredService<IReferenceCopies>();
        _ = Task.Run(() => copies.Prune(groups.Load().SelectMany(g => g.Folders)));

        // Apply the Windows theme before the window shows, so it does not flash in the wrong one.
        _host.Services.GetRequiredService<ThemeService>().Start();

        // The counts on the icons are pictures: they are drawn again in the colors that ThemeService has just applied.
        TaskbarCount? taskbarCount = null;
        _host.Services.GetRequiredService<IWindowsThemeSource>().Changed += (_, _) =>
        {
            _host.Services.GetRequiredService<TrayIcon>().Redraw();
            taskbarCount?.Update();
        };

        // The links of rendered markdown open through the app's link opener; templates cannot take it any other way.
        MarkdownText.Links = _host.Services.GetRequiredService<ILinkOpener>();

        var window = _host.Services.GetRequiredService<MainWindow>();
        var app = _host.Services.GetRequiredService<AppWindowViewModel>();
        window.DataContext = app;
        MainWindow = window;

        // After the window's own handler, which refreshes the current repository: its list is then on, and is not run twice.
        var foreground = _host.Services.GetRequiredService<AppForeground>();
        window.Activated += (_, _) => foreground.Set(true);
        window.Deactivated += (_, _) => foreground.Set(false);
        _instance!.AgentsAtWork = () => app.AgentsWorking;

        // Before the first repository opens: what it holds then is known, and only what comes later is told.
        _host.Services.GetRequiredService<WaitingNotices>().Start();
        _host.Services.GetRequiredService<WindowsNotices>().Start();
        taskbarCount = TaskbarCount.Attach(window, _host.Services.GetRequiredService<WaitingCount>());
        window.Show();

        // The quick notes: the tray icon, the floating icon, the note box, and Ctrl+Alt+N. They do not depend on an
        // opened repository, so they start with the start screen; notes left pending by the last run are sorted again.
        _quickNoteWindows = new QuickNoteWindows(
            _host.Services.GetRequiredService<TrayViewModel>(),
            _host.Services.GetRequiredService<NoteBoxViewModel>(),
            _host.Services.GetRequiredService<TrayIcon>(),
            window);
        _quickNoteWindows.Start();
        _host.Services.GetRequiredService<QuickNotes>().ResumePending();

        // The start screen, or the environment check of --repo; the shell starts once a folder is entered.
        await app.StartAsync();
        _ready.TrySetResult();
    }

    // False when this start ends here: another app took over what it was asked for, or the developer keeps the older version.
    private async Task<bool> ClaimDataFolderAsync(AppOptions options)
    {
        var version = AppVersion.Of(typeof(App).Assembly);
        _instance = new AppInstance(options.DataRoot, version);
        _instance.Requested += (_, request) => WhenReady(app => app.OpenRequestAsync(request));
        _instance.EndRequested += (_, _) => WhenReady(app => app.EndAsync());

        // The saved language is in the data folder, which is not this start's yet.
        var localizer = new Localizer(options.Locale ?? AppLocales.FromCulture(CultureInfo.CurrentUICulture));
        try
        {
            var outcome = await _instance.StartAsync(
                new LaunchRequest(options.Repo, options.Group),
                agents => Dispatcher.InvokeAsync(() => AskToEndOlder(new OlderVersionQuestion(localizer, version, agents))).Task);
            if (outcome == InstanceOutcome.First && await EndAppsWithoutPipeAsync(options, localizer, version))
            {
                return true;
            }

            Shutdown(0);
        }
        catch (TimeoutException)
        {
            MessageBox.Show(localizer.Get("instance.noAnswer"), "sforge-app", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }

        return false;
    }

    // The apps before 0.6.0 have no pipe, so AppInstance does not meet them; false when the developer keeps them.
    private async Task<bool> EndAppsWithoutPipeAsync(AppOptions options, Localizer localizer, string version)
    {
        using var processes = new WindowsAppProcesses();
        return await new OlderApps(processes, Environment.ProcessId, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).ClearAsync(
            options.DataRoot,
            conversations => Dispatcher.InvokeAsync(() => AskToEndOlder(OlderVersionQuestion.ForConversations(localizer, version, conversations))).Task);
    }

    private static bool AskToEndOlder(OlderVersionQuestion question)
    {
        using (var windows = new WindowsThemeSource())
        {
            new MaterialThemeApplier().Apply(windows.AppsUseLightTheme ? AppTheme.Light : AppTheme.Dark);
        }

        return new OlderVersionWindow { DataContext = question }.ShowDialog() == true;
    }

    // From any thread, for what comes from outside the app: other starts and clicked notices.
    private void WhenReady(Func<AppWindowViewModel, Task> action) => Dispatcher.InvokeAsync(async () =>
    {
        await _ready.Task;
        await action(_host!.Services.GetRequiredService<AppWindowViewModel>());
    });

    protected override void OnExit(ExitEventArgs e)
    {
        // A start from now on waits for the data folder instead of asking this app to open something.
        _instance?.BeginEnd();

        // The tray icon goes at once (no stale icon in the notification area), and the hotkey is given back.
        _quickNoteWindows?.Dispose();

        AppRelauncher? relauncher = null;
        if (_host is { } host)
        {
            // First: an answer that still counts down is not sent, also not while the line below waits (countdown-owner).
            host.Services.GetRequiredService<QuestionDesk>().Dispose();

            // The wait below lets the window's thread go on, and nothing new may be told or clicked then.
            host.Services.GetRequiredService<WaitingNotices>().Stop();
            host.Services.GetRequiredService<WindowsNotices>().Dispose();

            // A pending 通過 is written before the services that write it go (leave-scope decision).
            WaitOnThisThread(host.Services.GetRequiredService<ManualCheckDesk>().LeaveAllAsync(isEnd: true), ChecksWait);
            relauncher = host.Services.GetRequiredService<AppRelauncher>();
            host.Services.GetRequiredService<OpenGroup>().Dispose();
            host.Services.GetRequiredService<WorkspaceSource>().Dispose();
            host.Services.GetRequiredService<WorkspaceDetailSource>().Dispose();
            host.Services.GetRequiredService<MergeSource>().Dispose();
            host.Services.GetRequiredService<MergeAnswerer>().Dispose();
            host.Services.GetRequiredService<TerminalSubagentSource>().Dispose();
            host.Services.GetRequiredService<TranscriptSource>().Dispose();
            host.Services.GetRequiredService<IdleStopper>().Dispose();

            // The app owns the claude sessions it started: stop them, close the permission pipe, then finish the
            // history. The process ends when OnExit returns (an await would return too early), so wait here, longer
            // than a claude gets to end on its own.
            Task.Run(async () =>
            {
                await host.Services.GetRequiredService<ClaudeSessionLauncher>().StopAllAsync();
                await host.Services.GetRequiredService<PermissionBroker>().DisposeAsync();
                await host.Services.GetRequiredService<SessionHistory>().FlushAsync();
                await host.Services.GetRequiredService<WaitStarts>().FlushAsync();
                await host.StopAsync();
            }).Wait(TimeSpan.FromSeconds(15));
            host.Dispose();
        }

        base.OnExit(e);
        _instance?.Dispose();

        // "Restart now": the new run starts only now, after the sessions, the pipe and the history above are done
        // (or their wait timed out), because it reads the same data folder
        // and would hand over to this one while this one has it.
        relauncher?.StartPending();
    }

    // The task continues on this thread, so a blocking wait would never end: the dispatcher keeps running meanwhile.
    private static void WaitOnThisThread(Task task, TimeSpan limit)
    {
        if (task.IsCompleted)
        {
            return;
        }

        var frame = new DispatcherFrame();
        _ = Task.WhenAny(task, Task.Delay(limit)).ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
    }

    /// <summary>Registers everything the app is made of; <paramref name="replace"/> puts other services in the place of some.</summary>
    internal static IHost BuildHost(AppOptions options, Dispatcher dispatcher, Action<IServiceCollection>? replace = null)
    {
        var builder = Host.CreateApplicationBuilder();

        // A desktop app has no console: log to the debugger only, not to the stdout of whoever started it.
        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();

        var services = builder.Services;
        services.AddSingleton(options);
        WebViewEnvironment.Configure(options.WebView2Folder);

        // The UI language of this run, once (live-strings): --locale, else the language saved in settings.json, else
        // the Windows display language. The language button's menu changes the saved one for the next launch.
        var settings = new AppSettings(options.DataRoot, new FileSystem());
        var windows = AppLocales.FromCulture(CultureInfo.CurrentUICulture);
        var language = new LanguageState(AppLocales.Resolve(options.Locale, settings.LoadLocale(), windows), windows, options.Locale);
        services.AddSingleton(settings);
        services.AddSingleton(language);
        services.AddSingleton(new Localizer(language.Run));
        services.AddSingleton<LanguageMenuViewModel>();

        // One model setting for the app: the title bar's menu changes what the next agent of AgentSessions starts with.
        services.AddSingleton(new AgentModelSetting(settings, options.ClaudeArguments));
        services.AddSingleton<ModelMenuViewModel>();

        // The version on the title bar: the one that the start compares with an app that already runs.
        services.AddSingleton(sp => ActivatorUtilities.CreateInstance<VersionViewModel>(sp, AppVersion.Of(typeof(App).Assembly)));
        services.AddSingleton(_ => new AppRelauncher());
        services.AddSingleton<IAppRelauncher>(sp => sp.GetRequiredService<AppRelauncher>());
        services.AddSingleton<IWindowsThemeSource, WindowsThemeSource>();
        services.AddSingleton<IThemeApplier, MaterialThemeApplier>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IMotionPreference, MotionPreference>();

        // The sforge CLI and the folder services of the start screen and the environment check (APP-18).
        services.AddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<IFileSystem, FileSystem>();
        services.AddSingleton(sp => new SforgeExeLocator(sp.GetRequiredService<IProcessRunner>(), File.Exists));
        services.AddSingleton<ISforgeService>(sp => new SforgeService(
            options.Sforge, sp.GetRequiredService<SforgeExeLocator>(), sp.GetRequiredService<IProcessRunner>(), sp.GetRequiredService<IFileSystem>()));
        // Every agent start checks the known sforge.exe and looks for it again (guard-find-or-refuse).
        services.AddSingleton<ISforgeFinder>(sp => new SforgeFinder(
            options.Sforge, sp.GetRequiredService<SforgeExeLocator>(), File.Exists, sp.GetRequiredService<Localizer>()));
        services.AddSingleton<ICommandRunner>(sp => new PowerShellCommandRunner(sp.GetRequiredService<IProcessRunner>(), TimeSpan.FromMinutes(10)));
        services.AddSingleton<ITerminalLauncher>(new TerminalLauncher(IsOnPath));
        services.AddSingleton(sp => new RecentFolders(options.DataRoot, sp.GetRequiredService<IFileSystem>()));
        services.AddSingleton<IFolderPicker, FolderPicker>();
        services.AddSingleton<IClipboardService, ClipboardService>();

        // The message box of the chats and of the start page: what Ctrl+V takes, and the files that @ finds.
        services.AddSingleton<IClipboardReader, ClipboardReader>();
        services.AddSingleton(_ => new AttachmentStore(options.DataRoot));
        services.AddSingleton<IMentionFiles, GitMentionFiles>();
        services.AddSingleton<MessageBoxServices>();

        // The repository button's menu on the title bar: File Explorer, and the main window's Snackbar for
        // "path copied" (MainWindow shows this queue; created with the window, on the UI thread).
        services.AddSingleton<IFolderOpener, FolderOpener>();
        services.AddSingleton<ILinkOpener, LinkOpener>();
        services.AddSingleton<IFileOpener, FileOpener>();
        services.AddSingleton<IFileLocator, FileLocator>();
        services.AddSingleton<SentFiles>();
        services.AddSingleton(_ => new SnackbarMessageQueue(TimeSpan.FromSeconds(3)));
        services.AddSingleton<INotificationService, NotificationService>();
        services.AddSingleton<Func<string, RepoMenuViewModel>>(sp => folder =>
            ActivatorUtilities.CreateInstance<RepoMenuViewModel>(sp, folder));

        // Clone from a remote (APP-18, screen A2): the ssh git uses, git clone itself, and the last parent folder.
        services.AddSingleton<ISshHostKeys>(sp => new SshHostKeys(sp.GetRequiredService<IProcessRunner>(), File.Exists));
        services.AddSingleton<IGitCloner>(sp => new GitCloner("git", sp.GetRequiredService<ISshHostKeys>()));
        services.AddSingleton(sp => new CloneSettings(options.DataRoot, sp.GetRequiredService<IFileSystem>()));

        // The state hub (APP-17, APP-24): created here on the UI thread, so every change reaches the screens there.
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(_ => new ForgeHub(SynchronizationContext.Current));
        services.AddSingleton<IRepositoryWatcher, RepositoryWatcher>();
        services.AddSingleton<WorkspaceDetailSource>();
        services.AddSingleton<IWorkspaceDetailSource>(sp => sp.GetRequiredService<WorkspaceDetailSource>());
        // The container fills WorkspaceSource's optional detail source and foreground with the registered ones.
        services.AddSingleton<WorkspaceSource>();
        services.AddSingleton<AppForeground>();
        services.AddSingleton<IAppForeground>(sp => sp.GetRequiredService<AppForeground>());
        services.AddSingleton<IWorkspaceSource>(sp => sp.GetRequiredService<WorkspaceSource>());

        // The chat back end (APP-22): headless claude sessions and their permission prompts. The broker is given as
        // an instance, so the container does not dispose it (it is IAsyncDisposable only; OnExit disposes it).
        var broker = new PermissionBroker(
            PermissionBroker.PipeNameFor(Environment.ProcessId), new ProcessRunner(), TimeSpan.FromSeconds(30));
        services.AddSingleton(broker);
        services.AddSingleton<IPermissionRegistry>(broker);
        services.AddSingleton(sp => new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", Environment.ProcessPath ?? "sforge-app.exe", options.DataRoot),
            new InteractiveProcessStarter(),
            new SystemEnvironmentSource(),
            sp.GetRequiredService<IPermissionRegistry>(),
            TimeProvider.System));

        // Quick notes: save first to the notes folder, then sort in the background with one short claude session per
        // note (the app's launcher; the sorter never joins the hub). The windows and the tray icon live in the View.
        services.AddSingleton<INoteStore>(_ => new NoteStore(options.NotesFolder, TimeProvider.System));
        services.AddSingleton(sp => new QuickNotes(
            sp.GetRequiredService<INoteStore>(),
            new ClaudeNoteSorter(sp.GetRequiredService<ClaudeSessionLauncher>().Create, options.NotesFolder, TimeProvider.System, options.ClaudeArguments),
            sp.GetRequiredService<RecentFolders>().Load));
        services.AddSingleton<INoteSubmitter>(sp => sp.GetRequiredService<QuickNotes>());
        services.AddSingleton(sp => new QuickNoteSettingsFile(options.DataRoot, sp.GetRequiredService<IFileSystem>()));
        services.AddSingleton(_ => new TrayIcon(options.DataRoot));
        services.AddSingleton<ITrayNotices>(sp => sp.GetRequiredService<TrayIcon>());
        services.AddSingleton<TrayViewModel>();

        // The Windows notices and the counts of what waits. Windows answers a click only once the app can open its target.
        services.AddSingleton(new WindowsNotices(
            NoticeIdentity.Of(options.DataRoot, AppOptions.DefaultDataRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), Environment.ProcessPath ?? "sforge-app.exe"),
            click => ((App)Current).WhenReady(_ =>
            {
                click();
                return Task.CompletedTask;
            })));
        services.AddSingleton<IWindowsNotices>(sp => sp.GetRequiredService<WindowsNotices>());
        services.AddSingleton<IWindowForeground, WindowForeground>();
        services.AddSingleton<Action<Action>>(action => dispatcher.BeginInvoke(action));
        services.AddSingleton<WaitingNotices>();
        services.AddSingleton<WaitingCount>();
        services.AddSingleton<NoteBoxViewModel>();
        // The Notes page follows the store; created with the main window, on the UI thread, where it shows the changes.
        services.AddSingleton<NotesViewModel>();

        // Shell: one instance for the application's lifetime.
        services.AddSingleton(sp =>
        {
            // The views below it are made by XAML, which cannot give them the clock.
            var window = ActivatorUtilities.CreateInstance<MainWindow>(sp);
            StageClock.SetOf(window, sp.GetRequiredService<StageClock>());
            return window;
        });
        services.AddSingleton<QuestionStatusViewModel>();
        services.AddSingleton<AppWindowViewModel>();
        services.AddSingleton<Func<StartViewModel>>(sp => () => ActivatorUtilities.CreateInstance<StartViewModel>(
            sp, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        services.AddSingleton<Func<CloneViewModel>>(sp => () => ActivatorUtilities.CreateInstance<CloneViewModel>(
            sp, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        services.AddSingleton<Func<string, EnvironmentCheckViewModel>>(sp => folder =>
            ActivatorUtilities.CreateInstance<EnvironmentCheckViewModel>(sp, folder));
        services.AddSingleton<MainViewModel>();
        // The chat beside the workspace list shows one conversation; the other screens pick which. It and the content say in
        // RightSide which of them shows.
        services.AddSingleton<RightSide>(sp => new RightSide(sp.GetRequiredService<INavigationService>()));
        services.AddSingleton<ChatPanelViewModel>();
        services.AddSingleton<IChatPanel>(sp => sp.GetRequiredService<ChatPanelViewModel>());
        services.AddSingleton<IChatsPage>(sp => sp.GetRequiredService<ChatsViewModel>());

        // The repository groups: the stored list, the open group with a feed (and a watcher) per other repository, and the
        // copies of those repositories that agents may read.
        services.AddSingleton<IGroupStore>(sp => new GroupStore(options.DataRoot, sp.GetRequiredService<IFileSystem>()));
        services.AddSingleton<IReferenceCopies>(sp => new ReferenceCopies(
            options.DataRoot, sp.GetRequiredService<IProcessRunner>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IGroupIssues>(sp => new GroupIssues(
            options.Sforge, sp.GetRequiredService<SforgeExeLocator>(), sp.GetRequiredService<IProcessRunner>()));
        services.AddSingleton<Func<string, IRepositoryFeed>>(sp => repository => new RepositoryFeed(
            sp.GetRequiredService<ForgeHub>(),
            repository,
            async cancellationToken => (await sp.GetRequiredService<SforgeExeLocator>().LocateAsync(options.Sforge, repository, cancellationToken)).Path,
            sp.GetRequiredService<IProcessRunner>(),
            new RepositoryWatcher(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<IAppForeground>()));
        services.AddSingleton<OpenGroup>();
        services.AddSingleton<ICollapsedRepositories>(sp => new CollapsedRepositories(options.DataRoot, sp.GetRequiredService<IFileSystem>()));
        services.AddSingleton<IOpenGroup>(sp => sp.GetRequiredService<OpenGroup>());
        services.AddSingleton<IReferenceSource>(sp => sp.GetRequiredService<OpenGroup>());

        // The services behind what waits (APP-15, APP-22): the app's agent sessions and their permission prompts, the merge
        // check of workspaces in phase pr, and sforge close.
        services.AddSingleton(sp => new AgentSessions(
            sp.GetRequiredService<ForgeHub>(),
            sp.GetRequiredService<ClaudeSessionLauncher>().Create,
            sp.GetRequiredService<PermissionBroker>(),
            sp.GetRequiredService<TimeProvider>(),
            options.ClaudeArguments,
            settings,
            sp.GetRequiredService<ISforgeFinder>(),
            sp.GetRequiredService<IReferenceSource>(),
            sp.GetRequiredService<AgentModelSetting>(),
            sp.GetRequiredService<AttachmentStore>()));
        services.AddSingleton(sp => new IdleStopper(sp.GetRequiredService<AgentSessions>(), settings.LoadIdleStop(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IAgentSessions>(sp => sp.GetRequiredService<AgentSessions>());
        services.AddSingleton<IConversations>(sp => sp.GetRequiredService<AgentSessions>());
        services.AddSingleton(sp => new SessionHistory(
            sp.GetRequiredService<ForgeHub>(), options.DataRoot, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new WaitStarts(sp.GetRequiredService<ForgeHub>(), options.DataRoot));
        services.AddSingleton<MergeSource>();
        services.AddSingleton<IMergeSource>(sp => sp.GetRequiredService<MergeSource>());
        services.AddSingleton(sp => new QuestionDesk(
            sp.GetRequiredService<ForgeHub>(), sp.GetRequiredService<IAgentSessions>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new MergeAnswerer(
            sp.GetRequiredService<ForgeHub>(), sp.GetRequiredService<IAgentSessions>(), desk: sp.GetRequiredService<QuestionDesk>()));
        services.AddSingleton<IClaudeSubagents>(sp => new ClaudeSubagents(new SystemEnvironmentSource(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<TerminalSubagentSource>();

        // The stage above 內容 and 對話: the transcripts of the agents that the app did not start, the output of background
        // commands, and what the developer can do about a quiet agent.
        services.AddSingleton<ITranscriptReader>(sp => new ClaudeTranscriptReader(new SystemEnvironmentSource(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<TranscriptSource>();
        services.AddSingleton<ICommandOutputReader, CommandOutputReader>();
        services.AddSingleton<IRoleStopper>(sp => new ClaudeRoleStopper(sp.GetRequiredService<IProcessRunner>(), "claude"));
        services.AddSingleton<IAgentTasks>(sp => sp.GetRequiredService<AgentSessions>());
        services.AddSingleton<AgentActions>();
        services.AddSingleton<StageClock>();
        services.AddSingleton(sp => new StageViewModel(
            sp.GetRequiredService<ForgeHub>(),
            sp.GetRequiredService<RightSide>(),
            sp.GetRequiredService<WorkspaceDetailViewModel>(),
            sp.GetRequiredService<IChatPanel>(),
            sp.GetRequiredService<WaitDesk>(),
            settings,
            sp.GetRequiredService<Localizer>(),
            sp.GetRequiredService<INotificationService>(),
            sp.GetRequiredService<TimeProvider>(),
            options.QuietAfter,
            sp.GetRequiredService<AgentActions>()));
        services.AddSingleton<IWorkspaceCloser, WorkspaceCloser>();
        // 放棄 on the detail page runs sforge abandon like 收尾 runs sforge close (abandon-shapes).
        services.AddSingleton<IWorkspaceAbandoner, WorkspaceAbandoner>();
        services.AddSingleton<Func<string, WorkspaceAbandonDialogViewModel>>(sp => workspaceId =>
            ActivatorUtilities.CreateInstance<WorkspaceAbandonDialogViewModel>(sp, workspaceId));
        // 已結束 of the workspace list and its read-only detail read the archive with sforge archive (archive-reads).
        services.AddSingleton<IArchiveReader>(sp => new ArchiveReader(
            sp.GetRequiredService<IProcessRunner>(),
            async (repository, cancellationToken) => (await sp.GetRequiredService<SforgeExeLocator>().LocateAsync(options.Sforge, repository, cancellationToken)).Path));
        // The Issues page reads and creates the tracker's issues with sforge issue; issues.json keeps 只看指派給我.
        services.AddSingleton<IIssueSource, IssueSource>();
        services.AddSingleton(sp => new IssueSettings(options.DataRoot, sp.GetRequiredService<IFileSystem>()));

        // Pages. The workspace list subscribes to the hub once, so it lives as long as the app.
        services.AddSingleton<ClaudeAvailability>();
        services.AddSingleton<IClaudeAvailability>(sp => sp.GetRequiredService<ClaudeAvailability>());

        // The start page starts chats only where the environment check found Claude Code.
        services.AddSingleton<HomeViewModel>();
        services.AddSingleton(sp => new WorkspacesViewModel(
            sp.GetRequiredService<ForgeHub>(),
            sp.GetRequiredService<IWorkspaceSource>(),
            sp.GetRequiredService<Localizer>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<IWorkspaceOpener>(),
            sp.GetRequiredService<IChatPanel>(),
            sp.GetRequiredService<IArchiveReader>(),
            sp.GetRequiredService<IOpenGroup>(),
            sp.GetRequiredService<ICollapsedRepositories>(),
            sp.GetRequiredService<IFileSystem>(),
            sp.GetRequiredService<INotificationService>(),
            sp.GetRequiredService<QuestionDesk>(),
            sp.GetRequiredService<WaitDesk>(),
            sp.GetRequiredService<RightSide>(),
            sp.GetRequiredService<StageViewModel>()));
        // The workspace detail (screen D) shows one workspace at a time and subscribes once, like the list. Its 規格
        // tab keeps line comments in the worktree's .sforge/review.json (feature F).
        services.AddSingleton<IReviewStore, ReviewStore>();
        // The lead's review stops (.sforge/review-stop.json) and the developer's answers (review-files).
        services.AddSingleton<IReviewStopStore, ReviewStopStore>();
        // The manual cases: sforge verify record, the evidence, what the lead was not told yet (.sforge/check-handoff.json),
        // and the cards, which outlive the page that shows them.
        services.AddSingleton<ICheckRecorder, CheckRecorder>();
        services.AddSingleton<ICheckHandoffStore, CheckHandoffStore>();
        services.AddSingleton<ICheckEvidence, CheckEvidence>();
        services.AddSingleton<IProgramLauncher, ProgramLauncher>();
        services.AddSingleton<ManualCheckDesk>();
        // What waits: the detail page handles it, and the rows of the workspaces say what was begun there (shared-source).
        services.AddSingleton(sp => new WaitDesk(
            sp.GetRequiredService<ForgeHub>(),
            sp.GetRequiredService<IAgentSessions>(),
            sp.GetRequiredService<IConversations>(),
            sp.GetRequiredService<QuestionDesk>(),
            sp.GetRequiredService<IFolderOpener>(),
            sp.GetRequiredService<Localizer>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ManualCheckDesk>(),
            sp.GetRequiredService<ILinkOpener>(),
            sp.GetRequiredService<IClipboardService>()));
        // The 草圖 tab's sketches (.sforge/sketches), their PNG, and the capture of the mockup on screen (handoff-format,
        // mockup-host).
        services.AddSingleton<ISketchStore, SketchStore>();
        services.AddSingleton<ISketchRenderer, WpfSketchRenderer>();
        services.AddSingleton<IMockupCapture, MockupCapture>();
        services.AddSingleton<WorkspaceDetailViewModel>();
        services.AddSingleton<IWorkspaceOpener>(sp => sp.GetRequiredService<WorkspaceDetailViewModel>());
        // The 對話 page subscribes once too; Claude Code's transcripts tell which chats can only be read.
        services.AddSingleton<IClaudeTranscripts>(_ => new ClaudeTranscripts(new SystemEnvironmentSource()));
        services.AddSingleton<ChatsViewModel>();
        // The Issues page subscribes once too; it reads the list every time it shows.
        services.AddSingleton(sp => new IssuesViewModel(
            sp.GetRequiredService<ForgeHub>(),
            sp.GetRequiredService<IIssueSource>(),
            sp.GetRequiredService<IssueSettings>(),
            sp.GetRequiredService<Localizer>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILinkOpener>(),
            sp.GetRequiredService<IConversations>(),
            sp.GetRequiredService<IAgentSessions>(),
            sp.GetRequiredService<IClaudeAvailability>(),
            sp.GetRequiredService<INotificationService>(),
            sp.GetRequiredService<IOpenGroup>(),
            sp.GetRequiredService<IGroupIssues>(),
            sp.GetRequiredService<IFileSystem>()));

        // Repository groups: the editor per use, and the state of the open group, which subscribes to the hub once too.
        services.AddSingleton<GroupStatus>();
        services.AddSingleton<IOpenTargets, OpenTargets>();
        services.AddSingleton(sp => new GroupServices(
            sp.GetRequiredService<IGroupStore>(),
            sp.GetRequiredService<IOpenGroup>(),
            group => new GroupEditorViewModel(
                group,
                sp.GetRequiredService<IGroupStore>(),
                sp.GetRequiredService<RecentFolders>(),
                sp.GetRequiredService<IFolderPicker>(),
                sp.GetRequiredService<IFileSystem>(),
                sp.GetRequiredService<Localizer>()),
            sp.GetRequiredService<GroupStatus>(),
            sp.GetRequiredService<IOpenTargets>(),
            sp.GetRequiredService<WorkspacesViewModel>(),
            sp.GetRequiredService<IssuesViewModel>()));

        replace?.Invoke(services);
        return builder.Build();
    }

    // Whether a program can be started by name: it is in one of the PATH folders.
    private static bool IsOnPath(string program) =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(folder => File.Exists(Path.Combine(folder, program)));
}
