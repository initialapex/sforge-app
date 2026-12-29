using Sforge.App.Core.Localization;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What the question says about an older version that cannot tell how many agents work.</summary>
public sealed class OlderVersionQuestionTests
{
    [Fact]
    [Trait("AC", "older-app.conversations")]
    public void OpenConversations_AreCounted_AndNotCalledAgentsAtWork()
    {
        var question = OlderVersionQuestion.ForConversations(new Localizer(AppLocale.TraditionalChinese), "0.7.0", 11);

        Assert.Equal("舊版還開著 11 個對話，結束後，正在工作的 agent 會停止。", question.AgentsText);
        Assert.Contains("0.7.0", question.QuestionText, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "older-app.conversations")]
    public void WithoutAConversation_TheLineIsAbsent() =>
        Assert.Null(OlderVersionQuestion.ForConversations(new Localizer(AppLocale.TraditionalChinese), "0.7.0", 0).AgentsText);
}
