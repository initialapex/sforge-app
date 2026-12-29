using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>The developer at the message box of a conversation.</summary>
internal static class BoxDriver
{
    /// <summary>Replaces what stands in the box.</summary>
    public static void Write(this MessageBoxViewModel box, string text) => box.Type(text, text.Length);

    /// <summary>Writes the text and presses Ctrl+Enter; nothing is sent while the box takes no message.</summary>
    public static void Send(this MessageBoxViewModel box, string text)
    {
        box.Write(text);
        if (box.SendCommand.CanExecute(null))
        {
            box.SendCommand.Execute(null);
        }
    }
}
