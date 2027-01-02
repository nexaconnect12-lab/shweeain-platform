using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using ShweEain.Core.Api.Moderation;

namespace ShweEain.Core.Api.Tests;

/// <summary>The word filter with the real list of <c>appsettings.json</c>.</summary>
public sealed class OffensiveWordsTests
{
    private static readonly OffensiveWordsOptions Options = Settings().GetSection(OffensiveWordsOptions.SectionName).Get<OffensiveWordsOptions>()!;

    internal static OffensiveWords Filter { get; } = new(Microsoft.Extensions.Options.Options.Create(Options));

    /// <summary>The real settings of Core.Api.</summary>
    internal static IConfigurationRoot Settings() => new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(Repository(), "src", "Services", "Core", "ShweEain.Core.Api", "appsettings.json"))
        .Build();

    internal static string Repository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "src", "ShweEain.slnx")))
        {
            folder = folder.Parent!;
        }

        return folder.FullName;
    }

    [Fact]
    public void Every_word_of_the_list_is_found_alone_and_in_a_sentence()
    {
        Assert.NotEmpty(Options.Words);
        Assert.Equal(Options.Words.Length, Options.Words.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(Options.Words, word =>
        {
            Assert.True(Filter.IsOffensive(word), word);
            Assert.True(Filter.IsOffensive(null, word.All(char.IsAscii) ? $"Hi, {word.ToUpperInvariant()}!" : $"မင်္ဂလာပါ {word} ။"), word);
        });
    }

    [Theory]
    [InlineData("fuuuuck off")]
    [InlineData("ｆｕｃｋ")]
    [InlineData("fu\u200Bck")]
    [InlineData("blow-job")]
    [InlineData("စောက် ရူး")]
    [InlineData("စောက်\u200Bရူး")]
    [InlineData("မင်းလိုးမသား")]
    [InlineData("ဆိုဖာပေါ်က ဖာသည်")]
    public void Drawn_out_split_and_hidden_spellings_are_found(string text) => Assert.True(Filter.IsOffensive(text));

    [Theory]
    [InlineData("")]
    [InlineData("Quiet common room near Serangoon MRT, no cockroaches, cooking allowed.")]
    [InlineData("Contact me about sex, age and rent. Room for: any sex.")]
    [InlineData("Dick and Scunthorpe assess the class in Sussex.")]
    [InlineData("Nude colour curtains, body massage chair, fire escort lift.")]
    [InlineData("We killed the bugs before you moved in.")]
    [InlineData("ဆိုဖာသည် အသစ်ဖြစ်ပါသည်။")]
    [InlineData("ဆိုဖာသည် မပါဝင်ပါ။ ဆိုဖာခံ ပါသည်။")]
    [InlineData("လိုးရှင်း၊ ကုလားထိုင်နှင့် ကုလားကာ ပါသည်။")]
    [InlineData("ကလီးယားပဲ၊ ခြင်နှင့် ပိုးများ သေအောင်သတ်ပြီးပါပြီ။")]
    [InlineData("မင်းကို သတ်မှတ်ထားသော အခန်းသို့ ငါလိုက်ပို့မယ်။")]
    [InlineData("အခန်းငှားလိုပါသည်။ ခွေးမွေး၍ ရပါသလား။")]
    public void Ordinary_texts_pass(string text) => Assert.False(Filter.IsOffensive(text));

    [Fact]
    public void Long_texts_take_no_time()
    {
        var watch = Stopwatch.StartNew();
        foreach (var piece in (string[])["f", "fu", "s ", "လိုး", "စောက်", " "])
        {
            Assert.False(Filter.IsOffensive(string.Concat(Enumerable.Repeat(piece, 20_000))));
        }

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), watch.Elapsed.ToString());
    }
}
