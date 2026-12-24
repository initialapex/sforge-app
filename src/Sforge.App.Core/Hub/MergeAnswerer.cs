using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>
/// Answers a PR or MR card for the developer (auto-answer-on-merge): once the merge check lists the workspace merged
/// while its app session waits on the card, it answers option 1 once, marked <see cref="PermissionAnswer.ByApp"/>.
/// <paramref name="post"/> runs the answer after the hub change that triggered it, never inside it.
/// With <paramref name="desk"/> the answer goes through it, so one that the developer picked at the same time is not sent too.
/// </summary>
public sealed class MergeAnswerer : IDisposable
{
    private readonly ForgeHub _hub;
    private readonly Func<string, PermissionAnswer, bool> _answer;
    private readonly Action<Action> _post;

    // The requests answered once already: a merged list that arrives again while the answer is out answers nothing.
    private readonly HashSet<string> _answered = new(StringComparer.Ordinal);
    private bool _disposed;

    public MergeAnswerer(ForgeHub hub, IAgentSessions sessions, Action<Action>? post = null, QuestionDesk? desk = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(sessions);
        _hub = hub;
        _answer = desk is null ? sessions.AnswerPermission : desk.Answer;
        _post = post ?? DefaultPost(SynchronizationContext.Current);
        hub.Changed += OnHubChanged;
        Observe(hub.State);
    }

    public void Dispose()
    {
        lock (_answered)
        {
            _disposed = true;
        }

        _hub.Changed -= OnHubChanged;
    }

    // The hub raises Changed under its lock; an answer applied inside it would reorder the changes other handlers see.
    private static Action<Action> DefaultPost(SynchronizationContext? context) =>
        context is null
            ? run => ThreadPool.QueueUserWorkItem(_ => run())
            : run => context.Post(_ => run(), null);

    private void OnHubChanged(object? sender, HubChangedEventArgs e) => Observe(e.State);

    // Every repository of the open group by the same rule; a conversation's many inputs do not build the others' views.
    private void Observe(HubState state)
    {
        ObserveRepository(state);
        foreach (var (repository, _) in state.Others.Where(o => o.Value.Merged.Count > 0))
        {
            ObserveRepository(state.In(repository)!);
        }
    }

    private void ObserveRepository(HubState state)
    {
        foreach (var workspaceId in state.Merged)
        {
            if (WorkspaceSessions.Find(state, workspaceId) is not { } session)
            {
                continue;
            }

            foreach (var pending in state.Permissions.Where(p => p.Ask.SessionId == session.SessionId))
            {
                if (pending.Ask.Questions is not { } questions
                    || PrCard.Read(questions) is not { Kind: PrCardKind.PullRequest or PrCardKind.MergeRequest } card)
                {
                    continue;
                }

                lock (_answered)
                {
                    if (_disposed || !_answered.Add(pending.Ask.RequestId))
                    {
                        continue;
                    }
                }

                var requestId = pending.Ask.RequestId;
                var answer = PermissionAnswer.Answered(new Dictionary<string, string>(StringComparer.Ordinal) { [card.Question] = card.MergedLabel }) with { ByApp = true };
                _post(() => _answer(requestId, answer));
            }
        }
    }
}
