using ShweEain.Wanted.Application;
using ShweEain.Wanted.Domain;

namespace ShweEain.Wanted.Tests;

/// <summary>Request text rules (T-25) and the protected-attribute term screen (T-15, C-12; Phase 15 security review M1, M3).</summary>
public sealed class WantedTextTests
{
    [Theory]
    [InlineData("Call 9\u200B1\u200B2\u200B3 4567")]
    [InlineData("Quiet \u202Etenant")]
    [InlineData("Quiet\u0007 tenant")]
    [InlineData("\uFEFFQuiet tenant")]
    [InlineData("Line\u2028break")]
    public void Invisible_and_control_characters_are_refused(string text)
    {
        var e = Assert.Throws<WantedDomainException>(() => WantedText.Create(null, text, 1500));
        Assert.Equal("wanted.description_invalid", e.Code);
    }

    [Fact]
    public void Myanmar_joiners_line_feeds_and_tabs_stay_allowed()
    {
        var text = WantedText.Create("အခန်း\u200Cရှာ\u200Dနေ", "Line one\nLine\ttwo", 1500);
        Assert.NotNull(text.My);
        Assert.Equal("Line one\nLine\ttwo", text.En);
    }

    [Theory]
    [InlineData("Looking for a Chinese flatmate", true)]
    [InlineData("FEMALE preferred", true)]
    [InlineData("Men only please", true)]
    [InlineData("Works in property management", false)]
    [InlineData("Malaysian student, quiet", false)]
    [InlineData("Quiet nurse, non-smoker", false)]
    public void Default_terms_match_whole_words_ignoring_case(string text, bool flagged) =>
        Assert.Equal(flagged, new WantedOptions().ReviewTermPattern!.IsMatch(text));

    [Fact]
    public void Terms_in_other_scripts_match_anywhere_and_an_empty_list_screens_nothing()
    {
        var options = new WantedOptions { ReviewTerms = ["ဘာသာ"] };
        Assert.Matches(options.ReviewTermPattern!, "ဘာသာတူ");
        Assert.Null(new WantedOptions { ReviewTerms = [] }.ReviewTermPattern);
    }
}
