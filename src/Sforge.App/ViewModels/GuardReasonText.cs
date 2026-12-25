using Sforge.App.Core.Bridge;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;

namespace Sforge.App.ViewModels;

/// <summary>
/// guard's reasons in the interface language, by rule code, with guard's own sentences below (guard-reason-language,
/// guard-reason-detail): only those name the branch or the tag.
/// </summary>
internal static class GuardReasonText
{
    // The codes with a text of their own: guard.<code> of the string table.
    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        "git-push-protected", "git-push-force", "git-push-all", "git-push-delete", "git-push-tags", "git-push-release-tag",
        "git-branch-force-delete", "gh-pr-merge", "glab-mr-merge", "gh-release", "gh-repo", "sforge-abandon", "sforge-release-finish",
        "esp-efuse", "esp-erase", "esp-security", "stm32-option-bytes", "nrf-erase", "west-erase",
    };

    /// <summary>One reason per text, in guard's order; null when there is none.</summary>
    public static IReadOnlyList<PermissionReason>? Read(PermissionAsked ask, Localizer localizer)
    {
        var reasons = new List<(string Text, List<string> Originals)>();
        foreach (var finding in ask.Findings)
        {
            var original = finding.Reason.Trim();
            var translated = Known.Contains(finding.Rule) ? localizer.Get(Key(finding.Rule, original)) : null;
            if ((translated ?? original) is not { Length: > 0 } text)
            {
                continue;
            }

            var at = reasons.FindIndex(r => r.Text == text);
            if (at < 0)
            {
                at = reasons.Count;
                reasons.Add((text, []));
            }

            if (translated is not null && original.Length > 0)
            {
                reasons[at].Originals.Add(original);
            }
        }

        if (reasons.Count == 0 && !string.IsNullOrWhiteSpace(ask.Note))
        {
            reasons.Add((localizer.Get("inbox.permission.guardFailed"), [ask.Note.Trim()]));
        }

        return reasons.Count == 0 ? null : [.. reasons.Select(r => new PermissionReason(r.Text, r.Originals))];
    }

    // This code has four sentences, and only two of them know the branch (guard-text-table).
    private static string Key(string rule, string original) =>
        rule == "git-push-protected"
        && !original.StartsWith("Pushes to the protected branch", StringComparison.Ordinal)
        && !original.StartsWith("Pushes the current branch", StringComparison.Ordinal)
            ? "guard.git-push-protected.uncertain"
            : "guard." + rule;
}
