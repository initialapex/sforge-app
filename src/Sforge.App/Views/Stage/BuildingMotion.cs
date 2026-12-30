using static Sforge.App.Views.Stage.BlockFigure;

namespace Sforge.App.Views.Stage;

/// <summary>
/// The house that the lead builds while its workspace is being created (building-scene decision), at one moment.
/// </summary>
/// <param name="Roof">Which house of the round it is: the next one has another roof.</param>
/// <param name="IsLit">The windows are lit: the workspace is there.</param>
/// <param name="Parts">How many blocks each part is above its place, in the order they are built; null for one that is not there.</param>
/// <param name="Flag">The same of the flag, which only a finished workspace has.</param>
internal sealed record HouseState(int Roof, bool IsLit, IReadOnlyList<double?> Parts, double? Flag);

/// <summary>What the lead does beside its house; the turns are in degrees.</summary>
/// <param name="X">How many blocks it stands beside the middle.</param>
/// <param name="Side">How far it turns to the house.</param>
internal readonly record struct BuilderPose(double X, double Side)
{
    /// <summary>How many pixels it is above the floor.</summary>
    public double Hop { get; init; }

    public (double X, double Y) Head { get; init; }

    public (double X, double Z) ArmLeft { get; init; }

    public double ArmRight { get; init; }

    /// <summary>The left leg; the right one goes the other way.</summary>
    public double Leg { get; init; }

    /// <summary>It has the tool of its usual work again, in place of the hammer.</summary>
    public bool HasPen { get; init; }

    /// <summary>How many blocks its desk is above its place; null while there is none.</summary>
    public double? Desk { get; init; }
}

/// <summary>The movements of the building scene, as the accepted mockup has them; all times are in seconds.</summary>
internal static class BuildingMotion
{
    public const int PartCount = 9;

    /// <summary>How long the lead works on one part.</summary>
    public const double PartTime = 1.35;

    /// <summary>From one empty place to the next.</summary>
    public const double RoundTime = 14.2;

    /// <summary>From the moment the workspace is there to the usual look of the lead at work.</summary>
    public const double HandoverTime = 2.6;

    /// <summary>Where the lead stands beside the house, in blocks from the middle.</summary>
    public const double LeadX = -8.8;

    /// <summary>How many roofs there are.</summary>
    public const int RoofCount = 3;

    private const double Built = PartCount * PartTime;

    // The whole house stands for a moment before it goes up.
    private const double LookTime = 1;
    private const double LiftTime = .8;

    private const double Side = 36;

    // From where a part falls, how far above its place it stops, and how far a house goes up, in blocks.
    private const double High = 58;
    private const double Loose = 1.1;
    private const double Away = 75;

    // How much higher the hammer hits for each part.
    private static readonly double[] Raise = [0, 0, 8, 6, 22, 22, 34, 42, 48];

    /// <summary>The half-built house of every picture that does not move.</summary>
    public static HouseState Still { get; } = new(0, false, [0, 0, 0, 0, 0, null, null, null, null], null);

    /// <summary>The lead at work while the animations are off.</summary>
    public static BuilderPose LeadStill { get; } = new(LeadX, Side) { ArmRight = 118, Head = (-4, -8) };

    /// <summary>The house <paramref name="time"/> after the building began.</summary>
    public static HouseState HouseAt(double time)
    {
        var round = time % RoundTime;
        var up = Part((round - Built - LookTime) / LiftTime);
        var parts = new double?[PartCount];
        for (var i = 0; i < PartCount; i++)
        {
            var since = round - (i * PartTime);
            if (since >= 0 && up < 1)
            {
                parts[i] = Fall(High - Loose, since / .42) + (Loose * (1 - Part((since - .88) / .06))) + (up * up * Away);
            }
        }

        return new((int)(time / RoundTime) % RoofCount, false, parts, null);
    }

    /// <summary>The lead <paramref name="time"/> after the building began.</summary>
    public static BuilderPose LeadAt(double time)
    {
        var round = time % RoundTime;
        if (round >= Built)
        {
            // It waves at the house and looks after it.
            var wave = round - Built;
            var on = Math.Min(1, wave / .25);
            var ends = Part((RoundTime - round) / .3);
            return new(LeadX, Side)
            {
                ArmRight = 58 - (40 * on),
                ArmLeft = (150 * on * ends, 14 * Math.Sin(wave * 9)),
                Head = (-6 + (24 * Part((wave - LookTime) / .5) * ends), -8),
            };
        }

        var at = Math.Min(PartCount - 1, (int)(round / PartTime));
        var since = round - (at * PartTime);
        var from = Raise[Math.Max(0, at - 1)];
        var raised = from + ((Raise[at] - from) * Smooth(Part(since / .5)));
        return new(LeadX, Side)
        {
            ArmRight = Ease(Hammer, since / PartTime) + raised,
            ArmLeft = (Between(8, 20, since / PartTime), 0),

            // It looks up at the part that falls.
            Head = (-10 + (raised * .45) + (16 * (1 - Part(since / .42))), -8),
        };
    }

    /// <summary>
    /// The house <paramref name="time"/> after the workspace was there, when it had been built for <paramref name="built"/>;
    /// null once it is gone.
    /// </summary>
    public static HouseState? HouseAfter(double time, double built)
    {
        var up = Part((time - 1.5) / .55);
        if (up >= 1)
        {
            return null;
        }

        var before = HouseAt(built);
        var away = up * up * Away;
        var missing = 0;
        var parts = new double?[PartCount];
        for (var i = 0; i < PartCount; i++)
        {
            parts[i] = away + (before.Parts[i] is { } low and <= Loose ? low * (1 - Part(time / .1)) : Fall(before.Parts[i] ?? High, (time - (.06 * missing++)) / .3));
        }

        return new(before.Roof, time > .55, parts, time < .5 ? null : Fall(High, (time - .5) / .3) + away);
    }

    /// <summary>The lead <paramref name="time"/> after the workspace was there, until its usual look.</summary>
    public static BuilderPose LeadAfter(double time)
    {
        var walk = Part((time - 1.75) / .6);
        var turn = Part((time - .55) / .3);
        var hop = time - .7;
        var pose = new BuilderPose(LeadX * (1 - Smooth(walk)), Side * (1 - Smooth(turn)))
        {
            HasPen = time >= 1.75,
            Hop = hop is > 0 and < .8 ? Ease(Hop, hop % .4 / .4) : 0,
            ArmLeft = (150 * Smooth(Part((time - .6) / .2)) * (1 - Smooth(Part((time - 1.5) / .2))), 10 * Math.Sin(time * 9)),
            ArmRight = 58 * (1 - turn),
            Head = (time < .55 ? 6 : time > 1.5 && walk < .3 ? 14 : 0, 0),
        };
        if (walk is > 0 and < 1)
        {
            var step = Ease(Swing, (time - 1.75) % .35 / .35);
            pose = pose with { Leg = step, ArmRight = step, ArmLeft = (-step, 0) };
        }

        if (time > 2.3)
        {
            var down = Part((time - 2.3) / .25);
            pose = pose with { Desk = Fall(High, down), ArmRight = 62 * down };
        }

        return pose;
    }

    private static double Part(double x) => Math.Clamp(x, 0, 1);

    // How far above its place something is that falls from there, faster and faster.
    private static double Fall(double from, double part) => from * (1 - (Part(part) * Part(part)));
}
