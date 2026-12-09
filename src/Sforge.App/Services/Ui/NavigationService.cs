using Microsoft.Extensions.DependencyInjection;
using Sforge.App.ViewModels;

namespace Sforge.App.Services.Ui;

/// <summary>Creates the page ViewModel from the container and makes it the shell's current page.</summary>
public sealed class NavigationService : INavigationService
{
    private readonly IServiceProvider _services;
    private readonly Lazy<MainViewModel> _shell;

    public NavigationService(IServiceProvider services)
    {
        _services = services;

        // Lazy breaks the cycle MainViewModel -> INavigationService -> MainViewModel.
        _shell = new Lazy<MainViewModel>(services.GetRequiredService<MainViewModel>);
    }

    public void NavigateTo<TViewModel>()
        where TViewModel : class
    {
        _shell.Value.CurrentViewModel = _services.GetRequiredService<TViewModel>();
    }
}
