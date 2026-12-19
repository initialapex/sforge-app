using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>
/// Only the newest stop waits (newest-stop-waits decision): an older mockup version or an earlier spec stop that was
/// never answered is superseded.
/// </summary>
public sealed class SupersededStopsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 14, 0, 0, TimeSpan.FromHours(8));

    private static ReviewStop Mockup(int version) =>
        new($"mockup-v{version}", ReviewStopKind.Mockup, version, $".sforge/scratch/x-v{version}.html", null, Now.AddMinutes(version));

    private static ReviewStop Final(int round, int minute) =>
        new("spec-final", ReviewStopKind.SpecFinal, null, null, round, Now.AddMinutes(minute));

    private static ReviewStop Mid(int round, int minute) =>
        new("spec-mid", ReviewStopKind.SpecMid, null, null, round, Now.AddMinutes(minute));

    private static ReviewStopAnswer Answer(string id, ReviewStopAnswerState state, int? round = null) => new(id, state, null, round, Now.AddHours(1));

    [Fact]
    [Trait("AC", "mockup-review.superseded")]
    public void OnlyTheHighestMockupVersion_Waits()
    {
        Assert.Equal([Mockup(3)], ReviewStops.Waiting([Mockup(1), Mockup(3), Mockup(2)], []));
    }

    [Fact]
    [Trait("AC", "mockup-review.superseded")]
    public void OnceTheHighestVersionIsAnswered_NoOlderVersionWaits()
    {
        Assert.Empty(ReviewStops.Waiting([Mockup(1), Mockup(2), Mockup(3)], [Answer("mockup-v3", ReviewStopAnswerState.Accepted)]));
    }

    [Fact]
    [Trait("AC", "mockup-review.superseded")]
    public void OnceRound2IsApproved_AnUnansweredRound1DoesNotWait()
    {
        ReviewStop[] stops = [Final(1, 1), Final(2, 2)];

        Assert.Equal([Final(2, 2)], ReviewStops.Waiting(stops, []));
        Assert.Empty(ReviewStops.Waiting(stops, [Answer("spec-final", ReviewStopAnswerState.Approved, 2)]));
    }

    [Fact]
    [Trait("AC", "mockup-review.superseded")]
    public void TheLatestSpecStop_SupersedesTheOtherKind_WhateverTheFileOrder()
    {
        Assert.Equal([Final(1, 2)], ReviewStops.Waiting([Final(1, 2), Mid(1, 1)], []));
        Assert.Equal([Mid(2, 3)], ReviewStops.Waiting([Mid(2, 3), Final(1, 2)], []));
    }

    [Fact]
    [Trait("AC", "mockup-review.superseded")]
    public void AMockupStopAndASpecStop_DoNotSupersedeEachOther()
    {
        Assert.Equal([Mockup(1), Final(1, 5)], ReviewStops.Waiting([Mockup(1), Final(1, 5)], []));
    }
}
