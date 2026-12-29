using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;

namespace Sforge.App.ViewModels;

/// <summary>One line of the list of files (MentionItem-n); the matched part of the name stands alone.</summary>
/// <param name="Repository">Null without a group: every file is in the one repository.</param>
public sealed record MentionRow(MentionEntry Entry, string Before, string Match, string After, string Folder, string? Repository, bool IsOwn, string SpokenName, string AutomationId);

/// <summary>The list of files under the text (MentionPopup).</summary>
public sealed partial class MentionListViewModel : ObservableObject
{
    // What PageUp and PageDown move: the rows that show at once.
    private const int Page = 6;

    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    private IReadOnlyList<MentionEntry> _entries = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedIndex))]
    private MentionEntry? _selected;

    /// <summary>沒有符合「…」的檔案; null while something matches.</summary>
    [ObservableProperty]
    private string? _emptyText;

    /// <summary>沒有搜尋 …：讀不到這個 repo。; null when every repository was read.</summary>
    [ObservableProperty]
    private string? _repositoryErrorText;

    /// <summary>The <see cref="Entries"/> as they show.</summary>
    [ObservableProperty]
    private IReadOnlyList<MentionRow> _rows = [];

    /// <summary>最近改過的檔案, over the list of a bare @; null otherwise.</summary>
    [ObservableProperty]
    private string? _titleText;

    /// <summary>正在讀檔案清單…; null once every repository was read.</summary>
    [ObservableProperty]
    private string? _loadingText;

    /// <summary>Enter 標記 · Esc 關閉; a folder can be gone into too. Null without a row.</summary>
    [ObservableProperty]
    private string? _keysText;

    /// <summary>3 / 12 (MentionCountText).</summary>
    [ObservableProperty]
    private string? _countText;

    public int SelectedIndex => IndexOf(Selected);

    /// <summary>The selected row for a screen reader: the focus stays in the text.</summary>
    [ObservableProperty]
    private string? _spokenText;

    /// <summary>The developer moved the selection himself, so files that are found later do not take it away.</summary>
    internal bool IsMoved { get; private set; }

    internal void Show(IReadOnlyList<MentionEntry> entries, IReadOnlyList<MentionRow> rows, bool isNewSearch)
    {
        var kept = isNewSearch || !IsMoved ? null : entries.FirstOrDefault(e => IsSame(e, Selected));
        IsMoved = kept is not null;
        Entries = entries;
        Rows = rows;
        Selected = kept ?? (entries.Count > 0 ? entries[0] : null);
        OnPropertyChanged(nameof(SelectedIndex));
    }

    /// <summary>An arrow goes around at the ends, a page stops there; false without a row.</summary>
    internal bool Move(MentionKey key)
    {
        if (Entries.Count == 0)
        {
            return false;
        }

        var last = Entries.Count - 1;
        var at = SelectedIndex;
        Selected = Entries[key switch
        {
            MentionKey.Up => at <= 0 ? last : at - 1,
            MentionKey.Down => at == last ? 0 : at + 1,
            MentionKey.PageUp => Math.Max(0, at - Page),
            _ => Math.Min(last, at + Page),
        }];
        IsMoved = true;
        return true;
    }

    internal static bool IsSame(MentionEntry entry, MentionEntry? other) =>
        other is not null && entry.Path == other.Path && RepositoryPaths.Same(entry.Repository.Folder, other.Repository.Folder);

    private int IndexOf(MentionEntry? entry)
    {
        for (var i = 0; i < Entries.Count; i++)
        {
            // Not the instance: a new reading of the files makes equal entries again.
            if (IsSame(Entries[i], entry))
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>
/// Follows the @ that is being typed and fills the list of files for it (mention-design). The files are read when the box
/// gets the focus or at the first key, and again at every new @; what was read before shows until then.
/// </summary>
internal sealed class MentionFinder(MessageBoxServices services, IMessageBoxOwner owner, MentionListViewModel list)
{
    private readonly Dictionary<string, Files> _files = new(RepositoryPaths.Comparer);

    // Where the @ stands and how far it was typed; null while the list is closed.
    private (int At, int End)? _token;
    private string _query = string.Empty;

    public (int At, int End)? Token => _token;

    /// <summary>The developer typed; only an @ that he typed opens the list.</summary>
    public void Typed(string before, string text, int caret, bool isAt)
    {
        if (IsNewAt(before, text, caret, isAt))
        {
            _token = (caret - 1, caret);
            Read();
        }
        else if (_files.Count == 0)
        {
            Read();
        }

        if (_token is { } token)
        {
            Follow(token.At, text, caret);
        }
    }

    /// <summary>Searches with what stands between the @ and the caret, or closes the list when that is no mark any more.</summary>
    public void Follow(int at, string text, int caret)
    {
        if (at >= text.Length || caret <= at || text[at] != '@' || QueryOf(text[(at + 1)..caret]) is not { } query)
        {
            Close();
            return;
        }

        _token = (at, caret);
        _query = query;
        Search(isNewSearch: true);
        list.IsOpen = true;
    }

    public void Close()
    {
        _token = null;
        list.IsOpen = false;
        list.SpokenText = null;
    }

    /// <summary>Reads the files of every repository again, except where a read is under way.</summary>
    public void Read()
    {
        foreach (var repository in owner.Repositories)
        {
            var files = _files.GetValueOrDefault(repository.Folder) ?? (_files[repository.Folder] = new Files());
            if (!files.IsReading)
            {
                _ = ReadAsync(repository, files);
            }
        }
    }

    private async Task ReadAsync(MentionRepository repository, Files files)
    {
        files.IsReading = true;
        try
        {
            files.Entries = await services.Mentions.ListAsync(repository).ConfigureAwait(true);
            files.IsRead = true;
        }
        finally
        {
            files.IsReading = false;
        }

        if (_token is not null)
        {
            Search(isNewSearch: false);
        }
    }

    private void Search(bool isNewSearch)
    {
        var repositories = owner.Repositories;
        if (repositories.Count == 0)
        {
            list.Show([], [], isNewSearch);
            return;
        }

        var read = repositories.Select(r => (Repository: r, Files: _files.GetValueOrDefault(r.Folder))).ToList();
        IReadOnlyList<MentionEntry> all = [.. read.SelectMany(r => r.Files?.Entries ?? [])];
        var entries = MentionSearch.Find(all, _query, repositories[0]);
        list.Show(entries, [.. entries.Select((e, i) => RowOf(e, i, entries.Count, repositories))], isNewSearch);

        var localizer = services.Localizer;
        var separator = localizer.Get("list.separator");
        var waiting = read.Where(r => r.Files is not { IsRead: true }).Select(r => r.Repository.Name).ToList();
        var unread = read.Where(r => r.Files is { IsRead: true, Entries: null }).Select(r => r.Repository.Name).ToList();
        list.TitleText = _query.Length == 0 && entries.Count > 0 ? localizer.Get("mention.recent") : null;
        list.LoadingText = waiting.Count == 0 ? null
            : waiting.Count == repositories.Count ? localizer.Get("mention.loading")
            : localizer.Format("mention.loading.repository", string.Join(separator, waiting));
        list.EmptyText = entries.Count == 0 && waiting.Count == 0 ? localizer.Format("mention.none", _query) : null;
        list.RepositoryErrorText = unread.Count == 0 ? null : localizer.Format("mention.unread", string.Join(separator, unread));
        ShowSelection();
    }

    /// <summary>The line under the list follows the selected row.</summary>
    public void ShowSelection()
    {
        list.KeysText = list.Selected is not { } selected ? null : services.Localizer.Get(selected.IsFolder ? "mention.keys.folder" : "mention.keys");
        list.SpokenText = list.SelectedIndex is >= 0 and var at ? list.Rows[at].SpokenName : null;
        list.CountText = list.Selected is null ? null : $"{list.SelectedIndex + 1} / {list.Entries.Count}";
    }

    private MentionRow RowOf(MentionEntry entry, int index, int count, IReadOnlyList<MentionRepository> repositories)
    {
        var localizer = services.Localizer;
        var path = entry.Path.TrimEnd('/');
        var slash = path.LastIndexOf('/');
        var name = entry.Path[(slash + 1)..];
        var folder = slash < 0 ? localizer.Get("mention.top") : path[..slash];
        var repository = repositories.Count > 1 ? entry.Repository.Name : null;
        var typed = _query[(_query.LastIndexOfAny(['/', ':']) + 1)..];
        var at = typed.Length == 0 ? -1 : name.IndexOf(typed, StringComparison.OrdinalIgnoreCase);
        string?[] spoken = [name, folder, repository, localizer.Format("mention.position", index + 1, count)];
        return new MentionRow(
            entry,
            at < 0 ? name : name[..at],
            at < 0 ? string.Empty : name.Substring(at, typed.Length),
            at < 0 ? string.Empty : name[(at + typed.Length)..],
            folder,
            repository,
            RepositoryPaths.Same(entry.Repository.Folder, repositories[0].Folder),
            string.Join(localizer.Get("name.separator"), spoken.OfType<string>()),
            $"MentionItem-{index + 1}");
    }

    // True when the change put an @ in front of the caret, where a mark can begin: not in an e-mail address.
    private static bool IsNewAt(string before, string text, int caret, bool isAt)
    {
        if (caret == 0 || text[caret - 1] != '@' || (caret > 1 && (char.IsAsciiLetterOrDigit(text[caret - 2]) || "._%+-".Contains(text[caret - 2], StringComparison.Ordinal))))
        {
            return false;
        }

        var (head, tail) = (text[..(caret - 1)], text[caret..]);
        return before.Length >= head.Length + tail.Length
            && before.StartsWith(head, StringComparison.Ordinal)
            && before.EndsWith(tail, StringComparison.Ordinal)
            // It stood there already, and what followed it was deleted.
            && (isAt || !before[head.Length..(before.Length - tail.Length)].StartsWith('@'));
    }

    // What to search for; null behind a blank, which ends a mark unless it is quoted, and behind the closing quote.
    private static string? QueryOf(string typed)
    {
        var quote = typed.IndexOf('"', StringComparison.Ordinal);
        if (quote < 0)
        {
            return typed.Any(char.IsWhiteSpace) ? null : typed;
        }

        var quoted = typed[(quote + 1)..];
        return (quote > 0 && typed[quote - 1] != ':') || quoted.Contains('"', StringComparison.Ordinal) || quoted.Contains('\n', StringComparison.Ordinal)
            ? null
            : typed[..quote] + quoted;
    }

    /// <summary>What was read of one repository; <see cref="Entries"/> stays null when it cannot be read.</summary>
    private sealed class Files
    {
        public IReadOnlyList<MentionEntry>? Entries { get; set; }

        public bool IsRead { get; set; }

        public bool IsReading { get; set; }
    }
}
