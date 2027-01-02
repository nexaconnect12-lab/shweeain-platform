using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ShweEain.Core.Api.Moderation;

namespace ShweEain.Core.Api.Tests;

/// <summary>The name check with the real lists of <c>appsettings.json</c> (K-89). All names are invented.</summary>
public sealed class PersonNamesTests
{
    private static readonly PersonNamesOptions Options = OffensiveWordsTests.Settings().GetSection(PersonNamesOptions.SectionName).Get<PersonNamesOptions>()!;

    private static readonly string[] PlaceLists = ["transitStations", "areas"];

    internal static PersonNames Check { get; } = new(Microsoft.Extensions.Options.Options.Create(Options));

    [Theory]
    [InlineData("Room near Bedok. Please contact Ko Aung.")]
    [InlineData("please contact ko aung")]
    [InlineData("Owner: Ma  Hla Hla")]
    [InlineData("Daw Khin Mya stays in the flat")]
    [InlineData("U Tun lives in the master room")]
    [InlineData("MA MAY")]
    [InlineData("Mg Mg Phyo")]
    [InlineData("Aunty Htay cooks every day")]
    [InlineData("Agent is Mr Tan")]
    [InlineData("call mr. lim for viewing")]
    [InlineData("Ms. Wong")]
    [InlineData("Call Jason for viewing")]
    [InlineData("WhatsApp: Zaw")]
    [InlineData("Hi, I'm Michelle")]
    [InlineData("My name is Siti")]
    [InlineData("Contact person: Farah")]
    [InlineData("Best room! Kyaw Zin")]
    [InlineData("Min Min Oo")]
    [InlineData("ကိုအောင်ကို ဆက်သွယ်ပါ")]
    [InlineData("ဆက်သွယ်ရန် ကိုကျော်ကျော်")]
    [InlineData("ဆက်သွယ်ရန်မသန္တာ")]
    [InlineData("အိမ်ရှင် ဒေါ်ခင်မြ")]
    [InlineData("ဦးလှ၊ အိမ်ရှင်")]
    [InlineData("ဆက်သွယ်ရန် - မအေးအေး")]
    [InlineData("ကျွန်တော့်နာမည်က ဂျွန်ပါ")]
    [InlineData("ကို\u200Bအောင်")]
    public void Likely_names_are_found(string text)
    {
        Assert.True(Check.HasName(text));
        Assert.True(Check.HasName(null, "ok", text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Common room near Ang Mo Kio MRT, S$850 a month, min 6 months.")]
    [InlineData("Room for U! Min 6 months, U may cook. Win win for both.")]
    [InlineData("Contact me in the app. Call now! WhatsApp only. Text may be slow.")]
    [InlineData("Call Mon to Fri after 6 pm. Available from 1 May.")]
    [InlineData("Contact Owner For Viewing. Looking For Female Tenant. This Is A Quiet Home.")]
    [InlineData("Near Mr DIY and Mr Bean, NTUC and Shwe restaurant.")]
    [InlineData("I saw the flat: less than 5 min walk to MRT.")]
    [InlineData("Myanmar owner, no agent fee. Uncle and aunty next door are friendly.")]
    [InlineData("akhan ko lin lin ma win ya")]
    [InlineData("အခန်းကို အောင်မြင်စွာ ငှားပြီးပါပြီ။")]
    [InlineData("လူ ၂ ဦးကျော် မနေရပါ။ တစ်ဦးတည်း နေနိုင်ပါသည်။")]
    [InlineData("၅ မိနစ် မကျော်ပါ။ မစိုးရိမ်ပါနှင့်။")]
    [InlineData("အခန်း မပြည့်သေးပါ။ မနိုင်ပါ။ မအေးပါ။")]
    [InlineData("လစဉ် ဒေါ်လာ ၈၀၀၊ စင်္ကာပူဒေါ်လာဖြင့် ပေးရန်")]
    [InlineData("မောင်နှမများ၊ ညီအစ်ကိုမောင်နှမ နေနိုင်ပါသည်။")]
    [InlineData("အိမ်ကိုသန့်ရှင်းအောင်ထားပါ။ အိမ်ကိုလှလှပပ ပြင်ထားသည်။")]
    [InlineData("ကျောင်းသားများအတွက် အခန်းငှားမည်။ ရထားဘူတာနှင့် ၅ မိနစ်")]
    public void Ordinary_texts_pass(string text) => Assert.False(Check.HasName(text), text);

    [Fact]
    public void Stations_and_areas_of_Singapore_are_not_names()
    {
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(OffensiveWordsTests.Repository(), "data", "seed", "location", "singapore-v1.json")));
        var places = PlaceLists
            .SelectMany(k => data.RootElement.GetProperty(k).EnumerateArray())
            .Select(p => p.GetProperty("name").GetProperty("en").GetString()!)
            .ToList();
        Assert.True(places.Count > 200);
        Assert.All(places, place => Assert.False(Check.HasName($"{place}. Room near {place} MRT, looking for {place} or {place.ToUpperInvariant()}"), place));
    }

    [Fact]
    public void Long_texts_take_no_time()
    {
        var watch = Stopwatch.StartNew();
        foreach (var piece in (string[])["a", "Ko ", "call ", "ကို", "မ", " "])
        {
            _ = Check.HasName(string.Concat(Enumerable.Repeat(piece, 20_000)));
        }

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), watch.Elapsed.ToString());
    }
}
