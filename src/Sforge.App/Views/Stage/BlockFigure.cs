using System.Windows.Media;
using System.Windows.Media.Media3D;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.Stage;

/// <summary>What a figure does for a moment on top of its look; the numbers are seconds since each began, null for not.</summary>
internal readonly record struct FigureActs(double? Walk, double? Say, double? Pop);

/// <summary>
/// One figure of blocks (block-figures decision), as the accepted mockup draws it: a block is 3 pixels, x is the centre of a
/// box, y its top and points down, z its centre. The parts of a role are built once and shared by all its figures; a figure
/// owns only the turns of its parts.
/// </summary>
internal sealed class BlockFigure
{
    public const double Block = 3;

    /// <summary>How many seconds one that speaks nods and waves.</summary>
    public const double SpeakTime = 1.68;

    // The turns of the working parts, in degrees over one round.
    private static readonly (double At, double Value)[] Hammer = [(0, 58), (.5, 140), (.68, 56), (.78, 70), (1, 58)];
    private static readonly (double At, double Value)[] DrawX = [(0, 62), (.25, 56), (.5, 68), (.75, 60), (1, 62)];
    private static readonly (double At, double Value)[] DrawZ = [(0, -14), (.25, 6), (.5, -8), (.75, 12), (1, -14)];
    private static readonly (double At, double Value)[] Glance = [(0, 38), (.55, 38), (.65, -4), (.9, -4), (1, 38)];
    private static readonly (double At, double Value)[] Swing = [(0, 0), (.25, 38), (.75, -38), (1, 0)];
    private static readonly (double At, double Value)[] Hop = [(0, 0), (.4, 14), (1, 0)];

    // art-design looks at its color cards, then holds them against the picture and tilts its head.
    private static readonly (double At, double Value)[] CardX = [(0, 84), (.28, 84), (.42, 76), (.88, 76), (1, 84)];
    private static readonly (double At, double Value)[] CardZ = [(0, 10), (.28, 10), (.42, 46), (.56, 38), (.7, 52), (.88, 46), (1, 10)];
    private static readonly (double At, double Value)[] LookY = [(0, -14), (.28, -14), (.42, -36), (.88, -36), (1, -14)];
    private static readonly (double At, double Value)[] Tilt = [(0, 0), (.42, 0), (.54, 13), (.66, 13), (.78, -11), (.88, -11), (1, 0)];

    // The architect measures its model storey by storey.
    private static readonly (double At, double Value)[] Rule = [(0, 38), (.2, 38), (.28, 58), (.48, 58), (.56, 80), (.82, 80), (1, 38)];
    private static readonly (double At, double Value)[] RuleHead = [(0, -18), (.2, -18), (.28, -10), (.48, -10), (.56, 0), (.82, 0), (1, -18)];

    // normal-user taps its phone twice, then looks up and wonders.
    private static readonly (double At, double Value)[] TapX = [(0, 34), (.12, 60), (.22, 38), (.34, 60), (.46, 34), (1, 34)];
    private static readonly (double At, double Value)[] TapZ = [(0, 22), (.12, 36), (.22, 24), (.34, 36), (.46, 22), (1, 22)];
    private static readonly (double At, double Value)[] Read = [(0, -20), (.5, -20), (.62, 5), (.88, 5), (1, -20)];
    private static readonly (double At, double Value)[] Wonder = [(0, 0), (.5, 0), (.66, 15), (.86, 15), (1, 0)];

    // pro-user moves its mouse there and back with a click at each end, and looks from one side of the screen to the other.
    private static readonly (double At, double Value)[] Click = [(0, 54), (.06, 47), (.14, 54), (.38, 54), (.45, 47), (.53, 54), (1, 54)];
    private static readonly (double At, double Value)[] MouseZ = [(0, 14), (.14, 14), (.32, -14), (.62, -14), (.8, 14), (1, 14)];
    private static readonly (double At, double Value)[] Screens = [(0, -12), (.4, -12), (.48, 14), (.86, 14), (.94, -12), (1, -12)];

    // How long the lines of the terminal are, twice a second.
    private static readonly double[][] Lines = [[.2, .7, .45, .8], [.75, .4, .8, .25], [.45, .8, .15, .6]];

    private readonly BlockParts _parts;
    private readonly Joint _head = new();
    private readonly Joint _armLeft = new();
    private readonly Joint _armRight = new();
    private readonly Joint _legLeft = new();
    private readonly Joint _legRight = new();
    private readonly Model3DGroup _figure = new();
    private readonly AxisAngleRotation3D _turn = new(new Vector3D(0, 1, 0), 0);
    private readonly TranslateTransform3D _shift = new();
    private readonly ScaleTransform3D[] _lines = [new(), new(), new()];
    private readonly Model3DGroup _mouth = new();
    private (FigureLook Look, bool IsWalking) _built = ((FigureLook)(-1), false);

    /// <param name="isGray">For a quiet agent: the colors have almost gone.</param>
    public BlockFigure(string role, bool isGray)
    {
        _parts = BlockParts.Of(RoleOf(role), isGray);
        var view = new Transform3DGroup();
        view.Children.Add(new RotateTransform3D(_turn));
        view.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), -14)));
        view.Children.Add(new ScaleTransform3D(1, -1, 1));
        view.Children.Add(_shift);
        _figure.Transform = view;
        Model = _figure;
    }

    public Model3D Model { get; }

    private static BlockRole RoleOf(string role) => role switch
    {
        "lead" => BlockRole.Lead,
        "implementer" => BlockRole.Implementer,
        "verifier" => BlockRole.Verifier,
        "ui-ux" => BlockRole.Designer,
        "art-design" => BlockRole.ArtDesign,
        "software-architect-designer" => BlockRole.Architect,
        "normal-user" => BlockRole.NormalUser,
        "pro-user" => BlockRole.ProUser,
        _ => BlockRole.Explorer,
    };

    /// <summary>Puts the figure as it is at <paramref name="time"/>.</summary>
    /// <param name="turn">Which way it looks, in degrees: the figures turn to the middle of the stage.</param>
    public void Pose(FigureLook look, FigureActs acts, double turn, double time)
    {
        var isWalking = acts.Walk is not null;
        Build(look, isWalking);
        var sits = !isWalking && (look & (FigureLook.Wait | FigureLook.Sit)) != 0;
        var waits = !isWalking && look == FigureLook.Wait;
        _turn.Angle = waits ? -20 : turn;
        (_shift.OffsetX, _shift.OffsetY) = (
            (look == FigureLook.Command ? -45 : waits ? -14 : 0) / Block,
            ((look == FigureLook.Gone ? -13 : sits ? -9 : 0) + (acts.Pop is { } pop and < .9 ? Ease(Hop, pop % .45 / .45) : 0)) / Block);

        foreach (var joint in (Joint[])[_head, _armLeft, _armRight, _legLeft, _legRight])
        {
            joint.Turn(0);
        }

        if (sits)
        {
            _legLeft.Turn(80);
            _legRight.Turn(80);
        }

        var (workX, workZ) = look == FigureLook.Work ? LeftAtWork(time) : default;
        _armLeft.Turn(workX, 0, workZ);
        PoseWork(look, time);
        if (acts.Say is { } say)
        {
            if (say < SpeakTime)
            {
                var nod = Between(0, 1, say % .42 / .42);

                // Away from what it does and back to it, each in the time of one nod.
                var speaks = Smooth(Math.Min(1, Math.Min(say, SpeakTime - say) / .42));
                var (x, y, z) = _head.Angles;
                _head.Turn(x + (((-9 * nod) - x) * speaks), y + (((6 * nod) - y) * speaks), z * (1 - speaks));
                var wave = Between(0, 1, say % .84 / .84);
                _armLeft.Turn(workX + ((58 - workX) * wave), 0, workZ + ((12 - workZ) * wave));
            }

            Show(_mouth, say < 1.8 && (int)(say / .1) % 2 == 1 ? _parts.MouthOpen : _parts.Mouth);
        }
        else
        {
            Show(_mouth, _parts.Mouth);
        }

        if (isWalking)
        {
            var step = Ease(Swing, acts.Walk!.Value % .35 / .35);
            _legLeft.Turn(step);
            _armRight.Turn(step);
            _legRight.Turn(-step);
            _armLeft.Turn(-step);
        }

        if (look == FigureLook.Need)
        {
            _armRight.Turn(165);
        }
    }

    // Only two roles work with the left arm too; it hangs down for the others.
    private (double X, double Z) LeftAtWork(double time) => _parts.Role switch
    {
        BlockRole.NormalUser => (Ease(TapX, time % 3.6 / 3.6), Ease(TapZ, time % 3.6 / 3.6)),
        BlockRole.ProUser => (Between(46, 62, time % .4 / .4), 14),
        _ => default,
    };

    private void PoseWork(FigureLook look, double time)
    {
        switch (look)
        {
            case FigureLook.Work when _parts.Role == BlockRole.Explorer:
                _armRight.Turn(78, 0, Between(22, -22, time % 4 / 4));
                _head.Turn(0, Between(-34, 34, time % 4 / 4));
                break;
            case FigureLook.Work when _parts.Role == BlockRole.ArtDesign:
                _armRight.Turn(Ease(CardX, time % 4 / 4), 0, Ease(CardZ, time % 4 / 4));
                _head.Turn(-4, Ease(LookY, time % 4 / 4), Ease(Tilt, time % 4 / 4));
                break;
            case FigureLook.Work when _parts.Role == BlockRole.Architect:
                _armRight.Turn(Ease(Rule, time % 3.6 / 3.6));
                _head.Turn(Ease(RuleHead, time % 3.6 / 3.6), -16);
                break;
            case FigureLook.Work when _parts.Role == BlockRole.NormalUser:
                _armRight.Turn(58, 0, -26);
                _head.Turn(Ease(Read, time % 3.6 / 3.6), 0, Ease(Wonder, time % 3.6 / 3.6));
                break;
            case FigureLook.Work when _parts.Role == BlockRole.ProUser:
                _armRight.Turn(Ease(Click, time % 1.6 / 1.6), 0, Ease(MouseZ, time % 1.6 / 1.6));
                _head.Turn(-9, Ease(Screens, time % 2.4 / 2.4));
                break;
            case FigureLook.Work:
                if (_parts.Role == BlockRole.Implementer)
                {
                    _armRight.Turn(Ease(Hammer, time % 1.5 / 1.5));
                }
                else
                {
                    _armRight.Turn(Ease(DrawX, time % 2.4 / 2.4), 0, Ease(DrawZ, time % 2.4 / 2.4));
                }

                if (_parts.Role == BlockRole.Verifier)
                {
                    _head.Turn(-14, Between(-20, 12, time % 4.8 / 4.8));
                }
                else
                {
                    _head.Turn(Between(-12, -7, time % 3 / 3), -10);
                }

                break;
            case FigureLook.Wait:
                _armLeft.Turn(34);
                _armRight.Turn(34);
                _head.Turn(0, Ease(Glance, time % 6 / 6));
                break;
            case FigureLook.Stale:
                _head.Turn(-24);
                break;
            case var _ when look.HasFlag(FigureLook.Sleep):
                _head.Turn(-22, 10);
                _armLeft.Turn(30);
                _armRight.Turn(30);
                break;
            case var _ when look.HasFlag(FigureLook.Tea):
                _armRight.Turn(62, 0, -10);
                break;
        }

        if (look is FigureLook.Wait or FigureLook.Command)
        {
            for (var i = 0; i < Lines.Length; i++)
            {
                _lines[i].ScaleX = Lines[i][(int)(time * 2) % 4];
            }
        }
    }

    // Which parts there are changes only with the look.
    private void Build(FigureLook look, bool isWalking)
    {
        if (_built == (look, isWalking))
        {
            return;
        }

        _built = (look, isWalking);
        _figure.Children.Clear();
        _figure.Children.Add(BlockParts.Light);
        if (look == FigureLook.Command || (look == FigureLook.Wait && !isWalking))
        {
            _figure.Children.Add(_parts.Terminal);
            foreach (var (line, scale) in _parts.TerminalLines.Zip(_lines))
            {
                scale.CenterX = line.Left;
                _figure.Children.Add(new Model3DGroup { Children = { line.Model }, Transform = scale });
            }
        }

        if (look == FigureLook.Command)
        {
            return;
        }

        var isGone = look == FigureLook.Gone;
        if (!isWalking && (isGone || (look & (FigureLook.Wait | FigureLook.Sit)) != 0))
        {
            _figure.Children.Add(_parts.Stool);
        }

        if (isGone)
        {
            // Only the hat is left, on the stool.
            _figure.Children.Add(new Model3DGroup { Children = { _parts.Hat }, Transform = new TranslateTransform3D(0, (50 / Block) + 9, -2) });
            return;
        }

        _figure.Children.Add(_parts.Body);
        _figure.Children.Add(_legLeft.At(2, 17.6, _parts.Leg));
        _figure.Children.Add(_legRight.At(-2, 17.6, _parts.Leg));
        _figure.Children.Add(_armLeft.At(5.6, 9.2, _parts.Arm));
        var holds = look.HasFlag(FigureLook.Tea) ? _parts.Cup
            : look is FigureLook.Work or FigureLook.Need || (isWalking && look is not FigureLook.Wait) ? _parts.Tool
            : null;
        _figure.Children.Add(_armRight.At(-5.6, 9.2, holds is null ? [_parts.Arm] : [_parts.Arm, holds]));
        _figure.Children.Add(_head.At(0, 9, _parts.Head, _parts.Hat, look.HasFlag(FigureLook.Shut) ? _parts.EyesShut : _parts.Eyes, _mouth));
        if (look == FigureLook.Work && !isWalking && _parts.Desk is { } desk)
        {
            _figure.Children.Add(desk);
        }
    }

    private static void Show(Model3DGroup group, Model3D model)
    {
        if (group.Children.Count != 1 || !ReferenceEquals(group.Children[0], model))
        {
            group.Children = [model];
        }
    }

    // There and back, slower at both ends.
    private static double Between(double from, double to, double round) => from + ((to - from) * Smooth(1 - Math.Abs((2 * round) - 1)));

    private static double Smooth(double x) => x * x * (3 - (2 * x));

    private static double Ease((double At, double Value)[] keys, double round)
    {
        for (var i = 1; i < keys.Length; i++)
        {
            if (round <= keys[i].At)
            {
                return keys[i - 1].Value + ((keys[i].Value - keys[i - 1].Value) * Smooth((round - keys[i - 1].At) / (keys[i].At - keys[i - 1].At)));
            }
        }

        return keys[^1].Value;
    }

    // A part that turns around its top, or the head around its neck.
    private sealed class Joint
    {
        private readonly AxisAngleRotation3D _x = new(new Vector3D(1, 0, 0), 0);
        private readonly AxisAngleRotation3D _y = new(new Vector3D(0, 1, 0), 0);
        private readonly AxisAngleRotation3D _z = new(new Vector3D(0, 0, 1), 0);

        public (double X, double Y, double Z) Angles => (_x.Angle, _y.Angle, _z.Angle);

        public void Turn(double x, double y = 0, double z = 0) => (_x.Angle, _y.Angle, _z.Angle) = (x, y, z);

        public Model3DGroup At(double x, double y, params Model3D[] models)
        {
            var place = new Transform3DGroup();
            place.Children.Add(new RotateTransform3D(_z));
            place.Children.Add(new RotateTransform3D(_y));
            place.Children.Add(new RotateTransform3D(_x));
            place.Children.Add(new TranslateTransform3D(x, y, 0));
            return new Model3DGroup { Children = [.. models], Transform = place };
        }
    }
}
