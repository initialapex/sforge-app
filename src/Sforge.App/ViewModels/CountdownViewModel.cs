using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>The countdown of a picked answer (undo-on-leave), as the card, the banner and a row show it.</summary>
public sealed partial class CountdownViewModel : ObservableObject
{
    /// <param name="place">Names where it is shown, for <see cref="QuestionDesk.Hold"/>.</param>
    public CountdownViewModel(QuestionDesk desk, ForgeHub hub, TimeProvider time, Localizer localizer, string requestId, string place)
    {
        _ = (desk, hub, time, localizer, place);
        RequestId = requestId;
    }

    public string RequestId { get; }

    /// <summary>"將送出：&lt;option&gt;".</summary>
    public string Text => throw new NotImplementedException();

    /// <summary>"N 秒後送出", or "已暫停，移開後繼續 · 還剩 N 秒" while it is held.</summary>
    public string RemainingText => throw new NotImplementedException();

    public bool IsHeld => throw new NotImplementedException();

    /// <summary>The pointer or the focus is in the area of the countdown.</summary>
    public void Hold(bool held) => throw new NotImplementedException();

    [RelayCommand]
    private void Undo() => throw new NotImplementedException();

    [RelayCommand]
    private void SendNow() => throw new NotImplementedException();
}
