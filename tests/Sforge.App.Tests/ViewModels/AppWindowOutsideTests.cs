using Sforge.App.Core.Cli;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.GroupHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A clicked notice whose repository has something left to fix: the developer enters anyway, or goes back.</summary>
public sealed class AppWindowOutsideTests : IDisposable
{
    private readonly GroupHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Theory]
    [InlineData("g1")]
    [InlineData(null)]
    public async Task TheClick_GoesOnOnceTheDeveloperEnters(string? group)
    {
        var (window, check, opening) = await AtTheCheckAsync(group);

        check.EnterCommand.Execute(null);

        Assert.True(await opening.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal((A, group), (window.RepositoryPath, window.Group?.Id));
    }

    [Theory]
    [InlineData("g1")]
    [InlineData(null)]
    public async Task TheClick_IsOverWhenTheDeveloperGoesBack(string? group)
    {
        var (_, check, opening) = await AtTheCheckAsync(group);

        check.BackCommand.Execute(null);

        Assert.False(await opening.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    private async Task<(AppWindowViewModel Window, EnvironmentCheckViewModel Check, Task<bool> Opening)> AtTheCheckAsync(string? group)
    {
        _h.Sforge.Then(Doctor.Report([.. Doctor.MachineOk(), Doctor.Item("git-repo", DoctorStatus.Ok), Doctor.Item("git-hooks", DoctorStatus.Need)]));
        var window = _h.Window();
        await window.StartAsync();

        var opening = window.EnsureOpenAsync(group, A);
        for (var i = 0; i < 100 && window.Page is not EnvironmentCheckViewModel { CanEnter: true }; i++)
        {
            await Task.Delay(20);
        }

        Assert.False(opening.IsCompleted);
        return (window, Assert.IsType<EnvironmentCheckViewModel>(window.Page), opening);
    }
}
