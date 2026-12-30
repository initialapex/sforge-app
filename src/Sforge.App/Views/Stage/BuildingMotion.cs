namespace Sforge.App.Views.Stage;

/// <summary>
/// The house that the lead builds while its workspace is being created (building-scene decision), at one moment.
/// </summary>
/// <param name="Roof">Which house of the round it is: the next one has another roof.</param>
/// <param name="IsLit">The windows are lit: the workspace is there.</param>
/// <param name="Parts">How many blocks each part is above its place, in the order they are built; null for one that is not there.</param>
/// <param name="Flag">The same of the flag, which only a finished workspace has.</param>
internal sealed record HouseState(int Roof, bool IsLit, IReadOnlyList<double?> Parts, double? Flag);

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

    /// <summary>The half-built house of every picture that does not move.</summary>
    public static HouseState Still => throw new NotImplementedException();

    /// <summary>The house <paramref name="time"/> after the building began.</summary>
    public static HouseState HouseAt(double time) => throw new NotImplementedException();

    /// <summary>
    /// The house <paramref name="time"/> after the workspace was there, when it had been built for <paramref name="built"/>;
    /// null once it is gone.
    /// </summary>
    public static HouseState? HouseAfter(double time, double built) => throw new NotImplementedException();
}
