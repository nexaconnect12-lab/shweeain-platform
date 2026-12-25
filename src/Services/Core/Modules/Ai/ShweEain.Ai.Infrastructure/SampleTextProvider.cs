using ShweEain.Ai.Application;

namespace ShweEain.Ai.Infrastructure;

/// <summary>Stand-in for development and tests: marked sample texts, no call, no cost at a provider. The usage is made up.</summary>
internal sealed class SampleTextProvider : IAiTextProvider
{
    public bool IsConfigured => true;

    public Task<AiReply> GenerateAsync(AiPrompt prompt, CancellationToken cancellationToken) =>
        Task.FromResult(new AiReply(prompt.Fields.ToDictionary(f => f, Text, StringComparer.Ordinal), 1000, 500));

    private static string Text(string field) => field switch
    {
        "titleMy" => "[နမူနာ] အခန်းငှားရန် ရှိပါသည်",
        "titleEn" => "[Sample] Room for rent",
        "descriptionMy" => "[နမူနာ] ဤစာသည် စမ်းသပ်ရန်သာ ဖြစ်ပါသည်။\nအသေးစိတ်ကို ကြော်ငြာတွင် ကြည့်နိုင်ပါသည်။",
        _ => "[Sample] This text is only for testing.\nPlease see the details in the ad.",
    };
}
