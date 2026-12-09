using Sforge.App.Core.Bridge;
using Sforge.App.Core.Theming;
using Sforge.App.Services;

namespace Sforge.App.Tests.Fakes;

/// <summary>Records what the app posts to the page and lets a test send page messages.</summary>
public sealed class FakeWebBridge : IWebBridge
{
    public event EventHandler<BridgeMessage>? MessageReceived;

    public List<BridgeMessage> Posted { get; } = [];

    public void Post(BridgeMessage message) => Posted.Add(message);

    public void Receive(BridgeMessage message) => MessageReceived?.Invoke(this, message);
}

/// <summary>Stands for the Windows app mode setting; a test switches it.</summary>
public sealed class FakeWindowsThemeSource(bool appsUseLightTheme) : IWindowsThemeSource
{
    public event EventHandler? Changed;

    public bool AppsUseLightTheme { get; private set; } = appsUseLightTheme;

    public void Switch(bool appsUseLightTheme)
    {
        AppsUseLightTheme = appsUseLightTheme;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Applies nothing; the app theme is not under test here.</summary>
public sealed class NullThemeApplier : IThemeApplier
{
    public void Apply(AppTheme theme)
    {
    }
}

/// <summary>Records which page ViewModel was asked for.</summary>
public sealed class FakeNavigationService : INavigationService
{
    public List<Type> Requested { get; } = [];

    public void NavigateTo<TViewModel>()
        where TViewModel : class => Requested.Add(typeof(TViewModel));
}
