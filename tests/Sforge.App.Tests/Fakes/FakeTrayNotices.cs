using Sforge.App.Services;

namespace Sforge.App.Tests.Fakes;

/// <summary>Records the Windows notices of the tray icon.</summary>
public sealed class FakeTrayNotices : ITrayNotices
{
    public List<string> Shown { get; } = [];

    public void Show(string text) => Shown.Add(text);
}
