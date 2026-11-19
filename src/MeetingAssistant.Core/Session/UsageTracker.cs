using MeetingAssistant.Core.Gemini;

namespace MeetingAssistant.Core.Session;

public sealed record UsageSnapshot(
    int TranscriptionRequests,
    int AnswerRequests,
    double AudioSecondsSubmitted,
    UsageInfo ReportedTokens,
    decimal EstimatedPaidTierCostUsd,
    int CallsWithoutUsageData,
    bool HasUnknownModelPrices)
{
    public static readonly UsageSnapshot Empty = new(0, 0, 0, UsageInfo.Empty, 0, 0, false);

    public string CostLabel =>
        $"≈ ${EstimatedPaidTierCostUsd:0.0000} if billed at paid-tier list prices (verified {ModelCatalog.PricesVerifiedOn})" +
        (CallsWithoutUsageData > 0 ? $"; {CallsWithoutUsageData} call(s) estimated from audio length" : "") +
        (HasUnknownModelPrices ? "; custom models not priced" : "") +
        ". Free-tier usage is not charged but is rate-limited.";
}

/// <summary>Accumulates actual usage metadata returned by Gemini and derives a clearly-labelled paid-tier estimate.</summary>
public sealed class UsageTracker
{
    private readonly object _gate = new();
    private UsageSnapshot _snapshot = UsageSnapshot.Empty;

    public UsageSnapshot Snapshot { get { lock (_gate) return _snapshot; } }

    public UsageSnapshot RecordTranscription(string model, UsageInfo? usage, TimeSpan audio, bool dedicatedTranscribeModel)
    {
        lock (_gate)
        {
            var effective = usage ?? EstimateFromAudio(audio, dedicatedTranscribeModel);
            var cost = ModelCatalog.EstimateCostUsd(model, effective);
            _snapshot = _snapshot with
            {
                TranscriptionRequests = _snapshot.TranscriptionRequests + 1,
                AudioSecondsSubmitted = _snapshot.AudioSecondsSubmitted + audio.TotalSeconds,
                ReportedTokens = usage is null ? _snapshot.ReportedTokens : _snapshot.ReportedTokens.Add(usage),
                EstimatedPaidTierCostUsd = _snapshot.EstimatedPaidTierCostUsd + (cost ?? 0),
                CallsWithoutUsageData = _snapshot.CallsWithoutUsageData + (usage is null ? 1 : 0),
                HasUnknownModelPrices = _snapshot.HasUnknownModelPrices || cost is null,
            };
            return _snapshot;
        }
    }

    public UsageSnapshot RecordLiveAudio(TimeSpan audio)
    {
        lock (_gate)
        {
            _snapshot = _snapshot with { AudioSecondsSubmitted = _snapshot.AudioSecondsSubmitted + audio.TotalSeconds };
            return _snapshot;
        }
    }

    public UsageSnapshot RecordLiveUsage(string model, UsageInfo usage)
    {
        lock (_gate)
        {
            var cost = ModelCatalog.EstimateCostUsd(model, usage);
            _snapshot = _snapshot with
            {
                ReportedTokens = _snapshot.ReportedTokens.Add(usage),
                EstimatedPaidTierCostUsd = _snapshot.EstimatedPaidTierCostUsd + (cost ?? 0),
                HasUnknownModelPrices = _snapshot.HasUnknownModelPrices || cost is null,
            };
            return _snapshot;
        }
    }

    public UsageSnapshot RecordAnswer(string model, UsageInfo? usage)
    {
        lock (_gate)
        {
            var cost = usage is null ? null : ModelCatalog.EstimateCostUsd(model, usage);
            _snapshot = _snapshot with
            {
                AnswerRequests = _snapshot.AnswerRequests + 1,
                ReportedTokens = usage is null ? _snapshot.ReportedTokens : _snapshot.ReportedTokens.Add(usage),
                EstimatedPaidTierCostUsd = _snapshot.EstimatedPaidTierCostUsd + (cost ?? 0),
                CallsWithoutUsageData = _snapshot.CallsWithoutUsageData + (usage is null ? 1 : 0),
                HasUnknownModelPrices = _snapshot.HasUnknownModelPrices || (usage is not null && cost is null),
            };
            return _snapshot;
        }
    }

    public void Reset()
    {
        lock (_gate) _snapshot = UsageSnapshot.Empty;
    }

    private static UsageInfo EstimateFromAudio(TimeSpan audio, bool dedicated)
    {
        long audioTokens = (long)Math.Ceiling(audio.TotalSeconds * (dedicated ? ModelCatalog.TranscribeAudioTokensPerSecond : ModelCatalog.GeneralAudioTokensPerSecond));
        long outputTokens = (long)Math.Ceiling(audio.TotalSeconds / 60.0 * 175); // Google's published transcript-length assumption
        return new UsageInfo(audioTokens, outputTokens, 0, audioTokens, audioTokens + outputTokens);
    }
}
