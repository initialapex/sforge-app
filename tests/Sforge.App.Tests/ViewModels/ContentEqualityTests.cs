using System.Reflection;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The detail page keeps content that is equal to the new one, so a property that equality misses would never change on the screen.</summary>
public sealed class ContentEqualityTests
{
    // Every call makes new lists; every value differs from what Other gives.
    private static object[] Samples() =>
    [
        new BannerViewModel(BannerState.Waiting) { DetailText = "a", SentCountText = "b", NotTakenText = "c", NotTakenLines = ["d"] },
        new OpenCardViewModel("a", "b", [new OptionViewModel("c", true)], "d", true, "e"),
        new CaseItemViewModel("a", "auto", "b", ["c"], "d"),
        new CheckCaseViewModel("a", "auto", CaseResult.Pass, "b", "c", "d", "e", ["f"], "g") { EvidencePath = "h" },
        new DetailExceptionsViewModel("a", "b", "c", "d", [new SkippedStepViewModel("e", "f", "g")]),
    ];

    public static TheoryData<int> Indexes => [.. Enumerable.Range(0, Samples().Length)];

    [Theory]
    [MemberData(nameof(Indexes))]
    public void TheSameContent_IsEqual_AndAnyOtherPropertyIsNot(int index)
    {
        var one = Samples()[index];
        Assert.Equal(one, Samples()[index]);
        Assert.Equal(one.GetHashCode(), Samples()[index].GetHashCode());

        foreach (var property in one.GetType().GetProperties().Where(p => p.CanWrite))
        {
            var changed = Samples()[index];
            property.SetValue(changed, Other(property, one));
            Assert.False(one.Equals(changed), $"{one.GetType().Name}.{property.Name} takes no part in the equality");
        }
    }

    private static object? Other(PropertyInfo property, object of) => property.GetValue(of) switch
    {
        string => "other",
        bool value => !value,
        Enum => Enum.ToObject(property.PropertyType, 0),
        _ => Array.CreateInstance(property.PropertyType.GetGenericArguments()[0], 0),
    };
}
