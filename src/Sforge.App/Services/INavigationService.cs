namespace Sforge.App.Services;

/// <summary>Shows a page by its ViewModel type (ViewModel-first navigation).</summary>
public interface INavigationService
{
    void NavigateTo<TViewModel>()
        where TViewModel : class;
}
