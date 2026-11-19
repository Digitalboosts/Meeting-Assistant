namespace MeetingAssistant.Core.Gemini;

public enum ModelRole { Transcription, GeneralAudio, LiveTranscription, Answer }

/// <summary>
/// Paid-tier list prices in USD per 1M tokens, copied from https://ai.google.dev/gemini-api/docs/pricing on 2026-10-03.
/// Used only for clearly-labelled estimates. Free-tier usage is not charged but is limited and, per Google's
/// pricing page, free-tier content may be used to improve Google's products.
/// </summary>
public sealed record ModelPrice(decimal InputPerMillion, decimal AudioInputPerMillion, decimal OutputPerMillion, string Note = "");

public sealed record KnownModel(string Id, ModelRole Role, string Description, ModelPrice? Price, bool FreeTierListed);

public static class ModelCatalog
{
    public const string PricesVerifiedOn = "2026-10-03";

    public const string DefaultTranscriptionModel = "gemini-3.5-transcribe";
    public const string DefaultGeneralAudioModel = "gemini-3.5-flash-lite";
    public const string DefaultLiveModel = "gemini-3.5-transcribe-live";
    public const string DefaultAnswerModel = "gemini-3.5-flash-lite";

    /// <summary>Documented audio token rates used to estimate cost when a response carries no usage data.</summary>
    public const int TranscribeAudioTokensPerSecond = 25;
    public const int GeneralAudioTokensPerSecond = 32;

    public static readonly IReadOnlyList<KnownModel> Models = new[]
    {
        new KnownModel("gemini-3.5-transcribe", ModelRole.Transcription,
            "Dedicated speech-to-text (Interactions API). Auto language detection incl. Hindi and code-switching.",
            new ModelPrice(2.00m, 2.00m, 12.00m, "~$0.005/min blended per Google's estimate"), true),
        new KnownModel("gemini-3.5-flash-lite", ModelRole.GeneralAudio,
            "General multimodal model prompted to transcribe audio. Cheapest audio-capable option.",
            new ModelPrice(0.30m, 0.30m, 2.50m), true),
        new KnownModel("gemini-3.1-flash-lite", ModelRole.GeneralAudio,
            "Older general multimodal model prompted to transcribe audio.",
            new ModelPrice(0.25m, 0.50m, 1.50m), true),
        new KnownModel("gemini-3.8-flash", ModelRole.GeneralAudio,
            "Most capable Flash model; more expensive.",
            new ModelPrice(0.75m, 0.75m, 3.75m, "promotional price through 2026-12-31; $1.50 / $7.50 from 2027-01-01"), true),
        new KnownModel("gemini-3.5-transcribe-live", ModelRole.LiveTranscription,
            "Real-time streaming speech-to-text over the Live API WebSocket (interim + final transcripts). Sessions last up to 10 minutes and are reconnected automatically.",
            new ModelPrice(3.50m, 3.50m, 21.00m, "~$0.009/min blended per Google's estimate"), true),
        new KnownModel("gemini-3.5-flash-lite", ModelRole.Answer,
            "Fast, economical answers. Default thinking level: minimal.",
            new ModelPrice(0.30m, 0.30m, 2.50m), true),
        new KnownModel("gemini-3.8-flash", ModelRole.Answer,
            "Higher-quality answers, slower and more expensive. Thinking levels: low/medium/high.",
            new ModelPrice(0.75m, 0.75m, 3.75m, "promotional price through 2026-12-31; $1.50 / $7.50 from 2027-01-01"), true),
        new KnownModel("gemini-3.6-flash", ModelRole.Answer,
            "Balanced Flash model.",
            new ModelPrice(0.75m, 0.75m, 3.75m, "promotional price through 2026-12-31"), true),
        new KnownModel("gemini-3.1-flash-lite", ModelRole.Answer,
            "Older economical model.",
            new ModelPrice(0.25m, 0.50m, 1.50m), true),
    };

    /// <summary>Documented input token limits (models pages, checked 2026-10-04).</summary>
    private static readonly Dictionary<string, int> InputTokenLimits = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gemini-3.8-flash"] = 1_048_576,
        ["gemini-3.6-flash"] = 1_048_576,
        ["gemini-3.5-flash-lite"] = 1_048_576,
        ["gemini-3.1-flash-lite"] = 1_048_576,
    };

    /// <summary>Assumed limit for model IDs we have not verified (deliberately conservative).</summary>
    public const int UnknownModelInputTokenLimit = 32_768;

    public static int InputTokenLimit(string modelId) =>
        InputTokenLimits.TryGetValue(modelId ?? "", out var limit) ? limit : UnknownModelInputTokenLimit;

    /// <summary>
    /// Token budget for resume/JD/background in one answer prompt: the configured cap, but never more than a quarter of the
    /// model's input limit (leaving room for instructions, transcript, previous Q&amp;A and the answer).
    /// </summary>
    public static int ProfileTokenBudget(string modelId, int configuredCap = Profile.ProfileContextService.DefaultTokenBudget) =>
        Math.Min(configuredCap, InputTokenLimit(modelId) / 4);

    public static IEnumerable<string> IdsFor(ModelRole role) => Models.Where(m => m.Role == role).Select(m => m.Id).Distinct();

    public static ModelPrice? PriceFor(string modelId) =>
        Models.FirstOrDefault(m => string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase))?.Price;

    /// <summary>Estimated paid-tier cost of a call. Returns null for unknown models.</summary>
    public static decimal? EstimateCostUsd(string modelId, UsageInfo usage)
    {
        var p = PriceFor(modelId);
        if (p is null) return null;
        long nonAudioInput = Math.Max(0, usage.InputTokens - usage.AudioInputTokens);
        decimal cost = nonAudioInput * p.InputPerMillion / 1_000_000m
                     + usage.AudioInputTokens * p.AudioInputPerMillion / 1_000_000m
                     + (usage.OutputTokens + usage.ThoughtTokens) * p.OutputPerMillion / 1_000_000m;
        return cost;
    }
}
