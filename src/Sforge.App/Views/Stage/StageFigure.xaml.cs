using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.Stage;

/// <summary>
/// One figure of the stage with its name, its state and its bubble. <see cref="Draw"/> puts it as it is at one moment; the
/// stage calls it for every frame of its clock.
/// </summary>
internal sealed partial class StageFigure : Button
{
    private const double WalkTime = .7;

    // The width of the shadow, and how much wider it is under a house.
    private const double ShadowWidth = 56;
    private const double HouseShadow = 50;

    // How long all of an action takes at most: the next one may replace it soon (action-typed-fast decision).
    private const double ActionTime = .6;

    private readonly ModelVisual3D _visual = new();
    private readonly string _role;
    private BlockFigure? _figure;
    private bool _isGray;
    private string? _lastText;
    private double? _walkAt;
    private double? _sayAt;
    private double? _nodAt;
    private double? _popAt;
    private double _from;
    private double _drawnAt;
    private bool _isAtRest = true;

    // When the lead began the house; null while it does not work on one.
    private double? _buildAt;

    // When its workspace was there, and for how long it had built then; null without a house that it finished.
    private (double At, double Built)? _finished;

    // How far beside the middle of its place it stands, in pixels, and how wide the stage is.
    private double _beside;
    private double _stageWidth;

    // A figure whose place changed slides there; only one that comes or goes walks.
    private bool _slidesOnly;

    public StageFigure(StageFigureViewModel figure)
    {
        InitializeComponent();
        _role = figure.Id == Core.Hub.AgentStage.LeadId ? "lead" : figure.Name;
        Scene.Children.Add(_visual);
        if (_role == "lead")
        {
            // Room for its house, at the same scale.
            (Scene.Width, Scene.Height) = (270, 188);
            (Camera.Width, Camera.Position) = (Scene.Width / BlockFigure.Block, new Point3D(0, -7.667, 100));
        }

        AutomationProperties.SetAutomationId(this, "agent-" + figure.Id);
        View = figure;
    }

    public StageFigureViewModel View { get; private set; } = null!;

    /// <summary>The house beside it as it was drawn last; null without one.</summary>
    internal HouseState? House { get; private set; }

    /// <summary>
    /// In which order the figures spoke. An action does not count (action-keeps-bubble-place decision): one that only did
    /// something is below 0, the first of them the highest.
    /// </summary>
    public int SaidAt { get; private set; }

    public bool IsLeaving { get; private set; }

    /// <summary>Where its place is, or was before it left.</summary>
    public Rect LastPlace { get; private set; }

    /// <summary>True when an <see cref="IsLeaving"/> figure is out of sight.</summary>
    public bool HasLeft { get; private set; }

    /// <summary>Which way it looks: to the middle of the stage. One that does not move turns at once.</summary>
    public double Turn
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Pose();
            }
        }
    }

    /// <summary>True while a frame of it differs from the one before.</summary>
    public bool Moves => _walkAt is not null || _sayAt is not null || _popAt is not null || View.Look is FigureLook.Work or FigureLook.Wait or FigureLook.Command;

    /// <param name="now">The time of the clock for one that shows its movements; null for one that is only put in place.</param>
    public void Show(StageFigureViewModel figure, int order, double? now)
    {
        var isNew = _figure is null;
        var before = View;
        View = figure;
        if (figure.Look != FigureLook.Work || figure.IsBuilding)
        {
            _finished = null;
        }
        else if (before.IsBuilding && _buildAt is { } began && now is { } finishedAt)
        {
            _finished = (finishedAt, finishedAt - began);
        }

        if (figure is not { Look: FigureLook.Work, IsBuilding: true })
        {
            _buildAt = null;
        }

        DataContext = figure;

        // WPF goes through the figures as they are drawn, and one with a bubble is drawn last: the Tab key needs the order from
        // left to right.
        TabIndex = order;
        ToolTip = string.Join('\u3000', new[] { figure.Name, figure.Source, figure.Sub, figure.Chip, figure.Speech is null ? null : $"「{figure.Speech}」" }.Where(t => !string.IsNullOrEmpty(t)));
        var isGray = figure.Look == FigureLook.Stale;
        if (_figure is null || isGray != _isGray)
        {
            _isGray = isGray;
            _figure = new BlockFigure(_role, isGray);
            _visual.Content = _figure.Model;
        }

        Scene.Opacity = isGray ? .82 : 1;
        Shadow.Visibility = figure is { Look: FigureLook.Gone, IsBuilding: false } ? Visibility.Collapsed : Visibility.Visible;
        Sleeping.Visibility = figure.Look.HasFlag(FigureLook.Sleep) ? Visibility.Visible : Visibility.Collapsed;
        if (figure.IsAction)
        {
            // What it said before is old when it is back, also when this figure never showed it.
            _lastText = figure.Said;
            SaidAt = SaidAt == 0 ? -order : SaidAt;
        }
        else if (figure.Speech != _lastText)
        {
            // The same text again, after an action, is nothing new.
            _lastText = figure.Speech;
            SaidAt = figure.Speech is null ? 0 : order;
        }

        if (isNew || figure.Speech != before.Speech)
        {
            Type(figure.Speech?.Length ?? 0);

            // A quiet one stays still.
            _sayAt = figure.Speech is null || isGray ? null : now;

            // One that still nods goes on with it: from the start again, its head would jump.
            _nodAt = _sayAt is not null && now - _nodAt < BlockFigure.SpeakTime ? _nodAt : _sayAt;
        }
    }

    /// <summary>Walks in from <paramref name="offset"/> pixels beside its place, or to a place that changed.</summary>
    public void WalkFrom(double offset, double now, bool isNew)
    {
        _from = offset;
        _slidesOnly = !isNew;
        _walkAt = now;
    }

    /// <summary>Walks out to the right, as nobody's figure any more.</summary>
    public void Leave(double distance, double now)
    {
        AutomationProperties.SetAutomationId(this, string.Empty);
        (IsLeaving, IsHitTestVisible, Focusable) = (true, false, false);
        Bubble.Visibility = Visibility.Collapsed;
        _from = distance;
        _slidesOnly = false;
        _walkAt = now;
    }

    /// <summary>Hops once more, so that the developer sees who asks.</summary>
    public void Pop(double now) => _popAt = now;

    /// <summary>Ends every movement of a moment at once.</summary>
    public void Rest()
    {
        HasLeft |= IsLeaving;
        _walkAt = _sayAt = _nodAt = _popAt = null;
        _finished = null;
        Type(View.Speech?.Length ?? 0);
        Offset.X = 0;
    }

    /// <param name="time">The time of the clock; null for a figure that does not move.</param>
    public void Draw(double? time)
    {
        var now = time ?? 0;
        (_drawnAt, _isAtRest) = (now, time is null);
        if (!_isAtRest && View is { Look: FigureLook.Work, IsBuilding: true })
        {
            _buildAt ??= now;
        }

        if (_walkAt is { } walkAt)
        {
            var part = Math.Clamp((now - walkAt) / WalkTime, 0, 1);
            var eased = part * part * (3 - (2 * part));
            Offset.X = _from * (IsLeaving ? eased : 1 - eased);
            Mover.Opacity = IsLeaving ? 1 - Math.Min(1, part * WalkTime / .3) : 1;
            if (part >= 1)
            {
                HasLeft = IsLeaving;
                _walkAt = null;
            }
        }

        if (_sayAt is { } sayAt && View.Speech is { } speech)
        {
            var letter = View.IsAction ? Math.Min(StageFigureViewModel.LetterTime, ActionTime / speech.Length) : StageFigureViewModel.LetterTime;
            Type((int)((now - sayAt) / letter) + 1);
            if (now - sayAt > Math.Max(1.7, speech.Length * letter))
            {
                _sayAt = _nodAt = null;
            }
        }

        if (now - _popAt >= .9)
        {
            _popAt = null;
        }

        Pose();
    }

    private void Pose()
    {
        var scene = SceneNow();
        House = scene.House;
        _beside = (scene.Lead?.X ?? (House is null ? 0 : BuildingMotion.LeadX)) * BlockFigure.Block;

        // After its house the usual work begins with its first moment.
        var time = _finished is { } finished ? _drawnAt - finished.At - BuildingMotion.HandoverTime : _drawnAt;
        _figure?.Pose(View.Look, new(_slidesOnly ? null : _drawnAt - _walkAt, _drawnAt - _nodAt, _drawnAt - _popAt), Turn, time, scene);
        Follow();
    }

    private HouseScene SceneNow()
    {
        if (_finished is { } finished)
        {
            var since = _drawnAt - finished.At;
            return since < BuildingMotion.HandoverTime ? new(BuildingMotion.HouseAfter(since, finished.Built), BuildingMotion.LeadAfter(since)) : default;
        }

        return !View.IsBuilding ? default
            : View.Look != FigureLook.Work ? new(BuildingMotion.Still, null)
            : _isAtRest || _buildAt is not { } began ? new(BuildingMotion.Still, BuildingMotion.LeadStill)
            : new(BuildingMotion.HouseAt(_drawnAt - began), BuildingMotion.LeadAt(_drawnAt - began));
    }

    /// <summary>Gives everything the width of its place, on a stage of <paramref name="stageWidth"/>, before it is measured.</summary>
    public void Fit(double width, double stageWidth, bool isTight, bool speaks)
    {
        Words.Width = width;
        Bubble.Visibility = speaks ? Visibility.Visible : Visibility.Collapsed;
        Bubble.MaxWidth = Math.Max(0, isTight ? Math.Min(280, stageWidth - 16) : width - 10);
        Panel.SetZIndex(this, speaks ? 1 : 0);
    }

    /// <summary>Puts everything where it is in its place, once it has its size.</summary>
    public void Place(double left, double width, double stageWidth)
    {
        LastPlace = new Rect(left, 0, width, 0);
        _stageWidth = stageWidth;
        Canvas.SetLeft(Scene, (width - Scene.Width) / 2);
        Follow();
    }

    // The bubble goes with the lead that stands beside its house, and the shadow is under both; the name stays in the middle.
    private void Follow()
    {
        var (left, width) = (LastPlace.Left, LastPlace.Width);
        Shadow.Width = House is null || View.Look == FigureLook.Gone ? ShadowWidth
            : ShadowWidth + (HouseShadow * _beside / (BuildingMotion.LeadX * BlockFigure.Block));
        Canvas.SetLeft(Shadow, ((width - Shadow.Width) / 2) + (House is null ? _beside : 0));
        Canvas.SetLeft(Sleeping, (width / 2) + 26 + _beside);
        var bubble = Bubble.DesiredSize.Width;
        var x = Math.Max(8 - left, Math.Min(_stageWidth - 8 - left - bubble, ((width - bubble) / 2) + _beside));
        Canvas.SetLeft(Bubble, x);
        Tail.X = (width / 2) + _beside - x;
    }

    // The letters to come are there from the start, only not to be seen: the bubble has its size at once.
    private void Type(int letters)
    {
        var text = View.Speech ?? string.Empty;
        letters = Math.Clamp(letters, 0, text.Length);
        (Said.Text, Coming.Text) = (text[..letters], text[letters..]);

        // The ellipsis would show before the letters that it stands for.
        Speech.TextTrimming = letters < text.Length ? TextTrimming.None : TextTrimming.CharacterEllipsis;
    }
}
