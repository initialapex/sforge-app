using Sforge.App.Services;

namespace Sforge.App.Tests.Fakes;

/// <summary>Records the Snackbar messages, with the action button text and action when there is one.</summary>
public sealed class FakeSnackbar : INotificationService
{
    public List<string> Messages { get; } = [];

    public List<(string Message, string ActionText, Action Action)> WithAction { get; } = [];

    public void Show(string message) => Messages.Add(message);

    public void Show(string message, string actionText, Action action)
    {
        Messages.Add(message);
        WithAction.Add((message, actionText, action));
    }

    /// <summary>Presses the action button of the last message shown with this text.</summary>
    public void Press(string message) => WithAction.Last(m => m.Message == message).Action();
}
