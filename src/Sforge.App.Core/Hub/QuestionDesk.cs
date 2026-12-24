using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>
/// The one way the app answers an AskUserQuestion prompt (countdown-owner): every screen puts its picks here, they are kept
/// in the hub, and a prompt is sent once, whoever is first. A pick on a single question that takes one option is sent after
/// <see cref="Delay"/>, also when its page is not shown any more.
/// </summary>
/// <param name="post">Runs what the timer starts on the thread of the hub; null for the context the desk was created on.</param>
public sealed class QuestionDesk(ForgeHub hub, IAgentSessions sessions, TimeProvider time, Action<Action>? post = null) : IDisposable
{
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(5);

    /// <summary>A second of the countdown of this request id went by, for the texts that show what is left.</summary>
    public event EventHandler<string>? Ticked;

    /// <summary>
    /// Sets the pick of one question. On a single question an option starts the countdown anew and 其他 stops it; option 1
    /// of a local Merge card has none, its card asks for the confirmation (undo-scope).
    /// </summary>
    public void Pick(string requestId, int question, QuestionPick pick) => throw new NotImplementedException();

    /// <summary>復原: stops the countdown and takes back the pick.</summary>
    public void Undo(string requestId) => throw new NotImplementedException();

    /// <summary>
    /// Sends the drafted answers now (立即送出, 送出回答). False when a question has no answer, the prompt is gone or already
    /// sent, or the agent did not take it; then the draft stays and says why.
    /// </summary>
    public bool Send(string requestId) => throw new NotImplementedException();

    /// <summary>Sends an answer that did not come from the draft, as the app's own for a merged PR; once per prompt.</summary>
    public bool Answer(string requestId, PermissionAnswer answer) => throw new NotImplementedException();

    /// <summary>
    /// The pointer or the focus came to (<paramref name="held"/>) or left <paramref name="place"/>, which shows the
    /// countdown: it stands still while any place holds it (pause-area).
    /// </summary>
    public void Hold(string requestId, string place, bool held) => throw new NotImplementedException();

    /// <summary>The app closes: what still counts down is not sent.</summary>
    public void Dispose()
    {
        _ = (hub, sessions, time, post, Ticked);
        throw new NotImplementedException();
    }
}
