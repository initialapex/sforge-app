using System.Runtime.InteropServices;
using System.Windows.Input;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>
/// Another process that comes to the front takes the keyboard from the window of a test, at any moment. The bench gives it
/// back, so a test sees only what the app does with the focus.
/// </summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class LostWindowFocusTests
{
    // What Windows does to the window that had the focus.
    private static void TakeTheFocus() => SetFocus(IntPtr.Zero);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EscStillClosesThePanel(bool isDrained) => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Pass(12);
        b.Click("agent-a");
        Assert.True(b.Shows("agent-actions"));

        TakeTheFocus();
        if (isDrained)
        {
            ViewHost.Drain();
            Assert.True(b.Shows("agent-actions"));
        }

        b.Shortcut(Key.Escape);
        Assert.False(b.Shows("agent-actions"));
        Assert.Equal("agent-a", AppBench.Focused);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheFocusedElement_IsStillKnown(bool isDrained) => AppBench.Alone(_ => { }, b =>
    {
        b.WaitFor("HomePage");
        b.Click("NavIssues");
        b.Click("NewTaskButton");

        TakeTheFocus();
        if (isDrained)
        {
            ViewHost.Drain();
        }

        Assert.Equal("NewTaskBox", AppBench.Focused);
    });

    // The keeper only undoes what Windows took: focus that the app itself gives up stays given up.
    [Fact]
    public void WhatTheAppGivesUp_StaysGivenUp() => AppBench.Alone(_ => { }, b =>
    {
        b.WaitFor("HomePage");
        b.Click("NewTaskButton");

        Keyboard.ClearFocus();
        ViewHost.Drain();

        Assert.NotEqual("NewTaskBox", AppBench.Focused);
    });

    [DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr window);
}
