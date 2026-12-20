using System.Windows;
using System.Windows.Controls;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>Styles the repositories in the repository button's menu; its fixed items keep the app's menu style.</summary>
public sealed class RepoMenuItemStyleSelector : StyleSelector
{
    public Style? Repository { get; set; }

    public override Style? SelectStyle(object item, DependencyObject container) => item is RepoMenuRepository ? Repository : null;
}
