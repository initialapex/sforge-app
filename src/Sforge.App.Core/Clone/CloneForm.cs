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
    public static CloneNameProblem CheckName(string? name) => throw new NotImplementedException();

    /// <summary>The destination folder: the parent without trailing separators, then the name.</summary>
    public static string Destination(string parent, string name) => throw new NotImplementedException();
}
