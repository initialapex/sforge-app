using System.IO;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;
using Sforge.App.Core.Messages;
using Sforge.App.Services;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>The clipboard as Ctrl+V finds it; null <see cref="Content"/>: Windows refuses the read.</summary>
public sealed class FakeClipboardReader : IClipboardReader
{
    public ClipboardContent? Content { get; set; } = new();

    public ClipboardContent? Read() => Content;
}

/// <summary>The files of each repository, by its folder; a folder in <see cref="Unreadable"/> cannot be read.</summary>
public sealed class FakeMentionFiles : IMentionFiles
{
    public Dictionary<string, string[]> Paths { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Unreadable { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folders that were asked for.</summary>
    public HashSet<string> Asked { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyList<MentionEntry>?> ListAsync(MentionRepository repository, CancellationToken cancellationToken = default)
    {
        Asked.Add(repository.Folder);
        return Task.FromResult<IReadOnlyList<MentionEntry>?>(
            Unreadable.Contains(repository.Folder) ? null : [.. Paths.GetValueOrDefault(repository.Folder, []).Select(p => new MentionEntry(repository, p))]);
    }
}

/// <summary>A message box in a conversation, over a clipboard, files and a picture folder of its own.</summary>
public sealed class BoxHarness : IMessageBoxOwner, IDisposable
{
    public const string App = @"C:\work\app";
    public const string Tools = @"C:\work\tools";
    public const string Docs = @"C:\work\docs";

    private static readonly byte[] Png = [1, 2, 3];

    public BoxHarness(bool needsText = false, bool pictureFolderFails = false)
    {
        NeedsText = needsText;

        // A file where the folder would be: nothing can be written below it.
        var root = pictureFolderFails ? Path.Combine(Data, "blocked") : Data;
        Directory.CreateDirectory(Data);
        if (pictureFolderFails)
        {
            File.WriteAllText(root, string.Empty);
        }

        Box = new MessageBoxViewModel(new MessageBoxServices(new Localizer(AppLocale.TraditionalChinese), Clipboard, new AttachmentStore(root), Mentions, Files), this);
    }

    public string Data { get; } = Path.Combine(Path.GetTempPath(), "sforge-box-" + Guid.NewGuid().ToString("N"));

    public MessageBoxViewModel Box { get; }

    public FakeClipboardReader Clipboard { get; } = new();

    public FakeMentionFiles Mentions { get; } = new();

    /// <summary>The developer's files; pasted pictures are real files below <see cref="Data"/>.</summary>
    public PictureFileSystem Files { get; } = new();

    public IReadOnlyList<MentionRepository> Repositories { get; set; } = [new("app", App)];

    public bool NeedsText { get; }

    public bool NamesRepositories { get; set; }

    /// <summary>What each send answers.</summary>
    public MessageSendResult Result { get; set; } = new(true);

    /// <summary>When set, a send answers only when it completes.</summary>
    public TaskCompletionSource<MessageSendResult>? Gate { get; set; }

    public List<(string Key, string Message, bool IsConfirmed)> Sent { get; } = [];

    public Task<MessageSendResult> SendAsync(string key, string message, bool isConfirmed)
    {
        Sent.Add((key, message, isConfirmed));
        return Gate?.Task ?? Task.FromResult(Result);
    }

    public void PickMode(PermissionMode mode)
    {
    }

    public void RetryMode()
    {
    }

    public void Dispose() => Directory.Delete(Data, recursive: true);

    /// <summary>The developer types the text at the end of what is there.</summary>
    public void Type(string text)
    {
        foreach (var letter in text)
        {
            Box.Type(Box.Text + letter, Box.Text.Length + 1);
        }
    }

    public bool PastePicture(int width = 1920, int height = 1080)
    {
        Clipboard.Content = new ClipboardContent { Image = new ClipboardImage(Png, width, height) };
        return Box.Paste();
    }

    /// <summary>Copies the paths in File Explorer and pastes them; one that ends with \ is a folder.</summary>
    public bool PasteFiles(params string[] paths)
    {
        foreach (var path in paths)
        {
            if (path.EndsWith('\\'))
            {
                Files.Fake.Directories.Add(path.TrimEnd('\\'));
            }
            else
            {
                Files.Fake.Files[path] = "x";
            }
        }

        Clipboard.Content = new ClipboardContent { Paths = [.. paths.Select(p => p.TrimEnd('\\'))] };
        return Box.Paste();
    }

    public string[] Names => [.. Box.Attachments.Select(a => a.Name)];
}

/// <summary>Files in memory, and the real ones on the disk.</summary>
public sealed class PictureFileSystem : Core.Setup.IFileSystem
{
    public FakeFileSystem Fake { get; } = new();

    public bool DirectoryExists(string path) => Fake.DirectoryExists(path) || Directory.Exists(path);

    public bool FileExists(string path) => Fake.FileExists(path) || File.Exists(path);

    public bool DirectoryHasEntries(string path) => Fake.DirectoryHasEntries(path);

    public string? ReadAllText(string path) => Fake.ReadAllText(path);

    public void WriteAllText(string path, string text) => Fake.WriteAllText(path, text);
}
