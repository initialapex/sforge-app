using System.Windows.Media;
using System.Windows.Media.Media3D;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.Stage;

/// <summary>What a figure does for a moment on top of its look; the numbers are seconds since each began, null for not.</summary>
internal readonly record struct FigureActs(double? Walk, double? Say, double? Pop);

/// <summary>The house of a new task beside its lead (building-scene decision); nothing for every other figure.</summary>
/// <param name="House">Null once it is gone.</param>
/// <param name="Lead">What the lead does while the house moves; null for the usual pose of its look, with the hammer on the floor.</param>
internal readonly record struct HouseScene(HouseState? House, BuilderPose? Lead)
{
    public bool IsThere => House is not null || Lead is not null;
}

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
    internal static readonly (double At, double Value)[] Hammer = [(0, 58), (.5, 140), (.68, 56), (.78, 70), (1, 58)];
    private static readonly (double At, double Value)[] DrawX = [(0, 62), (.25, 56), (.5, 68), (.75, 60), (1, 62)];
    private static readonly (double At, double Value)[] DrawZ = [(0, -14), (.25, 6), (.5, -8), (.75, 12), (1, -14)];
    private static readonly (double At, double Value)[] Glance = [(0, 38), (.55, 38), (.65, -4), (.9, -4), (1, 38)];
    internal static readonly (double At, double Value)[] Swing = [(0, 0), (.25, 38), (.75, -38), (1, 0)];
    internal static readonly (double At, double Value)[] Hop = [(0, 0), (.4, 14), (1, 0)];

    // The middle of the house, in blocks from the middle of the place.
    private const double HouseX = 7;

    // How far the stage is seen from above, in degrees.
    private const double Above = -14;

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

    // test-lead takes a card, looks at both boxes and puts it into the orange one; the next goes into the blue one at once.
    private static readonly (double At, double Value)[] SortX = [(0, 46), (.07, 76), (.3, 76), (.36, 44), (.42, 76), (.5, 46), (.57, 76), (.74, 76), (.8, 38), (.87, 76), (1, 46)];
    private static readonly (double At, double Value)[] SortZ = [(0, 0), (.22, 0), (.3, 27), (.42, 27), (.5, 0), (.64, 0), (.74, -36), (.87, -36), (1, 0)];
    private static readonly (double At, double Value)[] SortHeadX = [(0, -18), (.07, -9), (.25, -9), (.33, -18), (.5, -18), (.57, -9), (.68, -9), (.77, -18), (1, -18)];
    private static readonly (double At, double Value)[] SortHeadY = [(0, -10), (.07, -10), (.12, -30), (.16, -30), (.21, 14), (.24, 14), (.3, -30), (.42, -30), (.5, -10), (.64, -10), (.72, 14), (.87, 14), (1, -10)];
    private static readonly (double At, double Value)[] SortHeadZ = [(0, 0), (.07, 0), (.12, 8), (.16, 8), (.21, -8), (.24, -8), (.3, 0), (1, 0)];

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

    // Beside a house the lead has a place and a turn of its own.
    private readonly Model3DGroup _lead = new();
    private readonly AxisAngleRotation3D _side = new(new Vector3D(0, 1, 0), 0);
    private readonly TranslateTransform3D _step = new();
    private readonly Prop[] _house = [.. Enumerable.Range(0, BuildingMotion.PartCount).Select(_ => new Prop(HouseX))];
    private readonly Prop _flag = new(HouseX);
    private readonly Prop _desk = new(0);
    private (FigureLook Look, bool IsWalking, bool HasScene, bool? HasPen) _built = ((FigureLook)(-1), false, false, null);

    /// <param name="isGray">For a quiet agent: the colors have almost gone.</param>
    public BlockFigure(string role, bool isGray)
    {
        _parts = BlockParts.Of(RoleOf(role), isGray);
        var view = new Transform3DGroup();
        view.Children.Add(new RotateTransform3D(_turn));
        view.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), Above)));
        view.Children.Add(new ScaleTransform3D(1, -1, 1));
        view.Children.Add(_shift);
        _figure.Transform = view;
        _lead.Transform = new Transform3DGroup { Children = { new RotateTransform3D(_side), _step } };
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
        "test-lead" => BlockRole.TestLead,
        _ => BlockRole.Explorer,
    };

    /// <summary>Puts the figure as it is at <paramref name="time"/>.</summary>
    /// <param name="turn">Which way it looks, in degrees: the figures turn to the middle of the stage.</param>
    /// <param name="scene">The house beside it.</param>
    public void Pose(FigureLook look, FigureActs acts, double turn, double time, HouseScene scene = default)
    {
        if (scene.Lead is { } lead)
        {
            PoseBuilder(look, lead, scene.House, acts.Say, turn);
            return;
        }

        var isWalking = acts.Walk is not null;
        Build(look, isWalking, scene);
        var sits = !isWalking && (look & (FigureLook.Wait | FigureLook.Sit)) != 0;
        var waits = !isWalking && look == FigureLook.Wait;
        _turn.Angle = waits ? -20 : turn;
        (_shift.OffsetX, _shift.OffsetY) = (
            (look == FigureLook.Command ? -45 : waits ? -14 : 0) / Block,
            ((look == FigureLook.Gone ? -13 : sits ? -9 : 0) + (acts.Pop is { } pop and < .9 ? Ease(Hop, pop % .45 / .45) : 0)) / Block);

        if (scene.House is { } house)
        {
            Put(house, null);
            _side.Angle = 0;
            Step(BuildingMotion.LeadX + _shift.OffsetX, _shift.OffsetY, turn);
            (_shift.OffsetX, _shift.OffsetY) = (0, 0);
        }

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
        }

        Speak(acts.Say);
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

    // Two roles work with the left arm too, and test-lead rests it on the edge of the desk; it hangs down for the others.
    private (double X, double Z) LeftAtWork(double time) => _parts.Role switch
    {
        BlockRole.NormalUser => (Ease(TapX, time % 3.6 / 3.6), Ease(TapZ, time % 3.6 / 3.6)),
        BlockRole.ProUser => (Between(46, 62, time % .4 / .4), 14),
        BlockRole.TestLead => (44, 10),
        _ => default,
    };

    // The lead builds, or finishes the house and goes to its desk.
    private void PoseBuilder(FigureLook look, BuilderPose lead, HouseState? house, double? say, double turn)
    {
        Build(look, false, new(house, lead));
        Put(house, lead.Desk);
        (_turn.Angle, _side.Angle) = (turn, lead.Side);
        (_shift.OffsetX, _shift.OffsetY) = (0, 0);
        Step(lead.X, lead.Hop / Block, turn);
        _head.Turn(lead.Head.X, lead.Head.Y);
        _armLeft.Turn(lead.ArmLeft.X, 0, lead.ArmLeft.Z);
        _armRight.Turn(lead.ArmRight);
        _legLeft.Turn(lead.Leg);
        _legRight.Turn(-lead.Leg);
        Speak(say);
    }

    private void Speak(double? say) => Show(_mouth, say < 1.8 && (int)(say.Value / .1) % 2 == 1 ? _parts.MouthOpen : _parts.Mouth);

    private void Put(HouseState? house, double? desk)
    {
        for (var i = 0; i < _house.Length; i++)
        {
            _house[i].Put(house?.Parts[i] is null ? null : _parts.House.Of(i, house.Roof, house.IsLit), house?.Parts[i]);
        }

        _flag.Put(_parts.House.Flag, house?.Flag);
        _desk.Put(_parts.Desk, desk);
    }

    // Moves the lead beside its house: to the right and up as the developer sees it, however the scene is turned.
    private void Step(double right, double up, double turn)
    {
        var seen = Matrix3D.Identity;
        seen.Rotate(new Quaternion(new Vector3D(1, 0, 0), -Above));
        seen.Rotate(new Quaternion(new Vector3D(0, 1, 0), -turn));
        var step = seen.Transform(new Vector3D(right, -up, 0));
        (_step.OffsetX, _step.OffsetY, _step.OffsetZ) = (step.X, step.Y, step.Z);
    }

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
            case FigureLook.Work when _parts.Role == BlockRole.TestLead:
                var sort = time % 4.8 / 4.8;
                _armRight.Turn(Ease(SortX, sort), 0, Ease(SortZ, sort));
                _head.Turn(Ease(SortHeadX, sort), Ease(SortHeadY, sort), Ease(SortHeadZ, sort));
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
    private void Build(FigureLook look, bool isWalking, HouseScene scene)
    {
        if (_built == (look, isWalking, scene.IsThere, scene.Lead?.HasPen))
        {
            return;
        }

        _built = (look, isWalking, scene.IsThere, scene.Lead?.HasPen);
        _figure.Children.Clear();
        _lead.Children.Clear();
        _figure.Children.Add(BlockParts.Light);
        var children = _figure.Children;
        if (scene.IsThere)
        {
            foreach (var prop in (Prop[])[.. _house, _flag, _desk])
            {
                _figure.Children.Add(prop.Model);
            }

            if (scene.Lead is null)
            {
                _figure.Children.Add(_parts.House.Dropped);
            }

            _figure.Children.Add(_lead);
            children = _lead.Children;
        }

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
            children.Add(_parts.Stool);
        }

        if (isGone)
        {
            // Only the hat is left, on the stool.
            children.Add(new Model3DGroup { Children = { _parts.Hat }, Transform = new TranslateTransform3D(0, (50 / Block) + 9, -2) });
            return;
        }

        children.Add(_parts.Body);
        children.Add(_legLeft.At(2, 17.6, _parts.Leg));
        children.Add(_legRight.At(-2, 17.6, _parts.Leg));
        children.Add(_armLeft.At(5.6, 9.2, _parts.Arm));
        var holds = scene.Lead is { HasPen: false } ? _parts.House.Hammer
            : scene is { House: not null, Lead: null } ? null
            : look.HasFlag(FigureLook.Tea) ? _parts.Cup
            : look is FigureLook.Work or FigureLook.Need || (isWalking && look is not FigureLook.Wait) ? _parts.Tool
            : null;
        children.Add(_armRight.At(-5.6, 9.2, holds is null ? [_parts.Arm] : [_parts.Arm, holds]));
        children.Add(_head.At(0, 9, _parts.Head, _parts.Hat, look.HasFlag(FigureLook.Shut) ? _parts.EyesShut : _parts.Eyes, _mouth));
        if (look == FigureLook.Work && !isWalking && !scene.IsThere && _parts.Desk is { } desk)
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
    internal static double Between(double from, double to, double round) => from + ((to - from) * Smooth(1 - Math.Abs((2 * round) - 1)));

    internal static double Smooth(double x) => x * x * (3 - (2 * x));

    internal static double Ease((double At, double Value)[] keys, double round)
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

    // A thing beside the lead that falls to its place, and goes up from there.
    private sealed class Prop
    {
        private readonly TranslateTransform3D _place;

        public Prop(double x)
        {
            _place = new(x, 0, 0);
            Model = new() { Transform = _place };
        }

        public Model3DGroup Model { get; }

        /// <param name="above">How many blocks it is above its place; null for not there.</param>
        public void Put(Model3D? model, double? above)
        {
            if (model is null || above is not { } up)
            {
                if (Model.Children.Count > 0)
                {
                    Model.Children = [];
                }

                return;
            }

            Show(Model, model);
            _place.OffsetY = -up;
        }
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
