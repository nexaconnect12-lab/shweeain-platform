using ShweEain.Ai.Application;
using ShweEain.Ai.Domain;

namespace ShweEain.Ai.Tests;

/// <summary>What is asked of the provider, and which answers are never shown (FR-AI-02, T-13).</summary>
public sealed class AdTextRulesTests
{
    private static readonly AdFact[] Facts =
    [
        new("What is offered", "a whole room"), new("Rent", "S$1200 per room per month"), new("Available from", "15 January 2027 (2027-01-15)"), new("Amenities", "Air conditioning / အဲကွန်း"),
    ];

    private static readonly AdTextJob Write = new(AiTask.Write, Facts, AdText.None, null, ["Lift", "ဓာတ်လှေကား", "Wi-Fi"]);

    [Fact]
    public void Writing_sends_the_answers_only_and_asks_for_both_languages()
    {
        var prompt = AdTextRules.Prompt(Write with { Text = new AdText(null, "my own secret words", null, null) }, 8000);
        Assert.Equal(["titleMy", "descriptionMy", "titleEn", "descriptionEn"], prompt.Fields);
        Assert.Contains("- Rent: S$1200 per room per month", prompt.User, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", prompt.User, StringComparison.Ordinal);
    }

    [Fact]
    public void Too_few_answers_or_no_text_are_refused_before_any_call()
    {
        Assert.Equal("ai.not_enough_answers", Assert.Throws<AiDomainException>(() => AdTextRules.Prompt(Write with { Facts = Facts[..2] }, 8000)).Code);
        Assert.Equal("ai.text_missing", Assert.Throws<AiDomainException>(() => AdTextRules.Prompt(new AdTextJob(AiTask.Improve, [], AdText.None, null, []), 8000)).Code);
        var onlyEnglish = new AdText(null, "Room", null, null);
        Assert.Equal("ai.text_missing", Assert.Throws<AiDomainException>(() => AdTextRules.Prompt(new AdTextJob(AiTask.Translate, [], onlyEnglish, AdLanguage.En, []), 8000)).Code);
    }

    [Fact]
    public void Translating_and_improving_ask_only_for_the_texts_there_are()
    {
        var text = new AdText("အခန်းငှားမည်", "Room", null, "Near the station.");
        Assert.Equal(["titleMy", "descriptionMy"], AdTextRules.Prompt(new AdTextJob(AiTask.Translate, [], text, AdLanguage.My, []), 8000).Fields);
        Assert.Equal(["titleEn"], AdTextRules.Prompt(new AdTextJob(AiTask.Translate, [], text, AdLanguage.En, []), 8000).Fields);
        Assert.Equal(["titleMy", "titleEn", "descriptionEn"], AdTextRules.Prompt(new AdTextJob(AiTask.Improve, [], text, null, []), 8000).Fields);
    }

    [Theory]
    [InlineData("Rent S$1,200 a month, free from 15 January 2027.", true)]
    [InlineData("လစဉ် ၁၂၀၀ ဒေါ်လာ", true)]
    [InlineData("Rent S$1300 a month.", false)]
    [InlineData("လစဉ် ၁၃၀၀ ဒေါ်လာ", false)]
    [InlineData("5 minutes to the station.", false)]
    [InlineData("With air conditioning. An uplifting place.", true)]
    [InlineData("The building has a lift.", false)]
    [InlineData("ဓာတ်လှေကားပါသည်", false)]
    [InlineData("Fast wi-fi included.", false)]
    [InlineData("CALL ME", false)]
    [InlineData("   ", false)]
    public void An_answer_that_says_more_than_the_advertiser_is_not_used(string description, bool usable) =>
        Assert.Equal(usable, Check(Write, description) is not null);

    [Fact]
    public void Missing_or_too_long_texts_are_not_used()
    {
        var prompt = AdTextRules.Prompt(Write, 8000);
        Assert.Null(AdTextRules.Check(Write, prompt, new Dictionary<string, string> { ["titleEn"] = "Room" }, new Screen()));
        Assert.Null(Check(Write, new string('a', AdTextRules.MaxDescription + 1)));
        Assert.NotNull(Check(Write, new string('a', AdTextRules.MaxDescription)));
    }

    [Fact]
    public void A_translation_may_use_the_numbers_of_the_text_and_no_others()
    {
        var job = new AdTextJob(AiTask.Translate, [], new AdText("တစ်လ ၉၀၀ ဒေါ်လာ၊ အပေါ်ငွေ ၁.၅ လ", null, null, null), AdLanguage.En, []);
        var prompt = AdTextRules.Prompt(job, 8000);
        Assert.Equal("S$900 a month, deposit 1.50 months", AdTextRules.Check(job, prompt, new Dictionary<string, string> { ["titleEn"] = " S$900 a month, deposit 1.50 months " }, new Screen())!.TitleEn);
        Assert.Null(AdTextRules.Check(job, prompt, new Dictionary<string, string> { ["titleEn"] = "S$900 a month, 2 months deposit" }, new Screen()));
    }

    private static AdText? Check(AdTextJob job, string description) =>
        AdTextRules.Check(job, AdTextRules.Prompt(job, 8000), new Dictionary<string, string> { ["titleMy"] = "အခန်း", ["titleEn"] = "Room", ["descriptionMy"] = "အခန်း", ["descriptionEn"] = description }, new Screen());

    private sealed class Screen : IAiTextScreen
    {
        public bool HasContactDetails(params string?[] texts) => texts.Any(t => t?.Contains("CALL ME", StringComparison.Ordinal) == true);
    }
}
