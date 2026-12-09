using System.Collections.Frozen;
using System.Globalization;

namespace Sforge.App.Core.Localization;

/// <summary>
/// Every text the app shows, in zh-TW and English, one entry per line. The same table goes to the web pages.
/// English plurals are written as <c>"{0} comment|{0} comments"</c>: argument {0} chooses the form
/// (1 takes the first form, every other number the second). zh-TW has one form.
/// </summary>
public static class Strings
{
    private static readonly (string Key, string ZhTw, string En)[] Entries =
    [
        ("app.title",            "sforge",                             "sforge"),
        ("nav.inbox",            "收件匣",                             "Inbox"),
        ("nav.workspaces",       "工作區",                             "Workspaces"),
        ("nav.chat",             "對話",                               "Chat"),
        ("chatPanel.toggle",     "收合或展開對話面板",                 "Collapse or expand the chat panel"),
        ("chatPanel.connecting", "正在連線網頁…",                      "Connecting to the web page…"),
        ("chatPanel.connected",  "網頁已連線 · {1} · {2} · {0} 個字串", "Web page connected · {1} · {2} · {0} string|Web page connected · {1} · {2} · {0} strings"),
        ("chatPanel.failed",     "網頁無法載入：{0}",                  "The web page did not load: {0}"),
        ("comments.count",       "{0} 則留言",                         "{0} comment|{0} comments"),
        ("web.bridgeTitle",      "橋接測試",                           "Bridge test"),
        ("web.received",         "收到 {0} 個字串 · {1} · {2}",        "Received {0} string · {1} · {2}|Received {0} strings · {1} · {2}"),
    ];

    private static readonly FrozenDictionary<string, (string ZhTw, string En)> ByKey =
        Entries.ToFrozenDictionary(e => e.Key, e => (e.ZhTw, e.En), StringComparer.Ordinal);

    /// <summary>Every key of the table.</summary>
    public static IReadOnlyCollection<string> Keys => ByKey.Keys;

    /// <summary>The raw text of a key, plural forms included. Throws <see cref="KeyNotFoundException"/> for an unknown key.</summary>
    public static string Get(AppLocale locale, string key)
    {
        var entry = ByKey[key];
        return locale == AppLocale.TraditionalChinese ? entry.ZhTw : entry.En;
    }

    /// <summary>The text of a key with its arguments filled in and, for a plural, the form chosen by argument {0}.</summary>
    public static string Format(AppLocale locale, string key, params object[] args)
    {
        var text = Get(locale, key);
        var forms = text.Split('|');
        if (forms.Length > 1)
        {
            text = args.Length > 0 && IsOne(args[0]) ? forms[0] : forms[1];
        }

        return string.Format(locale.ToCulture(), text, args);
    }

    /// <summary>The whole table in one locale, key to raw text, as the web pages receive it.</summary>
    public static IReadOnlyDictionary<string, string> Table(AppLocale locale) =>
        ByKey.ToDictionary(e => e.Key, e => locale == AppLocale.TraditionalChinese ? e.Value.ZhTw : e.Value.En, StringComparer.Ordinal);

    private static bool IsOne(object value) => value switch
    {
        int i => i == 1,
        long l => l == 1,
        _ => false,
    };
}
