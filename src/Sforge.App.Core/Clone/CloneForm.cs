namespace Sforge.App.Core.Clone;

/// <summary>Why a folder name cannot be used for a clone.</summary>
public enum CloneNameProblem
{
    None,
    Empty,

    /// <summary>One of <c>\ / : * ? " &lt; &gt; |</c> or a control character.</summary>
    InvalidCharacter,

    /// <summary>A Windows device name: CON, PRN, AUX, NUL, COM1-9, LPT1-9 (with or without an extension).</summary>
    Reserved,

    /// <summary>Ends with a space or a dot.</summary>
    TrailingDotOrSpace,
}

/// <summary>The rules of the clone form for the folder name and the destination (form-rules decision).</summary>
public static class CloneForm
{
    /// <summary>The characters Windows refuses in a file name, as the form names them.</summary>
    public const string InvalidCharacters = "\\ / : * ? \" < > |";

    private static readonly HashSet<string> DeviceNames = new(
        ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })],
        StringComparer.OrdinalIgnoreCase);

    public static CloneNameProblem CheckName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return CloneNameProblem.Empty;
        }

        if (name.Any(c => c < ' ' || "\\/:*?\"<>|".Contains(c, StringComparison.Ordinal)))
        {
            return CloneNameProblem.InvalidCharacter;
        }

        // Windows treats "CON", "con.txt" and "CON .txt" alike.
        if (DeviceNames.Contains(name.Split('.')[0].TrimEnd(' ')))
        {
            return CloneNameProblem.Reserved;
        }

        return name.EndsWith(' ') || name.EndsWith('.') ? CloneNameProblem.TrailingDotOrSpace : CloneNameProblem.None;
    }

    /// <summary>The destination folder: the parent without trailing separators, then the name.</summary>
    public static string Destination(string parent, string name)
    {
        ArgumentNullException.ThrowIfNull(parent);
        return parent.TrimEnd('\\', '/') + "\\" + name;
    }
}
