using System.Text;

namespace MeetingAssistant.Core.Profile;

/// <summary>One applied, immutable source of profile context.</summary>
public sealed class ProfileSection
{
    public required ProfileSectionKind Kind { get; init; }
    public required string SourceLabel { get; init; }
    public required string Text { get; init; }
    public required DerivedDocument Derived { get; init; }
    public int EstimatedTokens => Derived.TotalTokens;

    public string DisplayName => Kind switch
    {
        ProfileSectionKind.Resume => "Resume",
        ProfileSectionKind.JobDescription => "Job description",
        _ => "Additional background",
    };
}

/// <summary>
/// Immutable snapshot of the context that answers use. Every Apply / enable / disable / remove produces a new Version,
/// and each answer request captures exactly one snapshot.
/// </summary>
public sealed class AppliedProfile
{
    public static readonly AppliedProfile Empty = new() { Version = 0, Enabled = false, Sections = Array.Empty<ProfileSection>() };

    public required long Version { get; init; }
    public required bool Enabled { get; init; }
    /// <summary>Sections that were applied (including ones the user chose to include). Empty text is never stored.</summary>
    public required IReadOnlyList<ProfileSection> Sections { get; init; }

    public bool IsActive => Enabled && Sections.Count > 0;
    public IReadOnlyList<ProfileSection> ActiveSections => Enabled ? Sections : Array.Empty<ProfileSection>();
    public ProfileSection? Get(ProfileSectionKind kind) => Sections.FirstOrDefault(s => s.Kind == kind);

    public string Describe() => !Enabled
        ? "Off"
        : Sections.Count == 0 ? "On, but no documents are applied" : string.Join(" + ", Sections.Select(s => $"{s.DisplayName} ({s.SourceLabel})"));
}

public sealed record ProfilePromptBlock(ProfileSectionKind Kind, string SourceLabel, string Mode, string Text, int OmittedChunks, IReadOnlyList<string> OmittedHeadings);

/// <summary>The profile part of one answer prompt, built from a single <see cref="AppliedProfile"/> snapshot.</summary>
public sealed record ProfilePromptContext(long Version, IReadOnlyList<ProfilePromptBlock> Blocks, int EstimatedTokens, bool UsedExcerpts)
{
    public string Summary => string.Join(" + ", Blocks.Select(b => b.Kind switch
    {
        ProfileSectionKind.Resume => "Resume",
        ProfileSectionKind.JobDescription => "JD",
        _ => "Background",
    } + (b.Mode == "full" ? "" : " (excerpts)")));
}

/// <summary>Plain data used for optional encrypted persistence of the applied profile.</summary>
public sealed record PersistedProfile
{
    public int SchemaVersion { get; init; } = 1;
    public string ResumeText { get; init; } = "";
    public string ResumeSource { get; init; } = "";
    public string JobDescriptionText { get; init; } = "";
    public string JobDescriptionSource { get; init; } = "";
    public string AdditionalText { get; init; } = "";
    public bool Enabled { get; init; }
    public bool IncludeResume { get; init; } = true;
    public bool IncludeJobDescription { get; init; } = true;
    public bool IncludeAdditional { get; init; } = true;
}

/// <summary>
/// Holds the editable draft (what the user sees in the Profile tab) and the applied snapshot (what answers use).
/// Edits only take effect on <see cref="Apply"/>; enabling/disabling and removing documents take effect immediately.
/// Derived contexts are cached by content hash and rebuilt only when text changes. Single-threaded (UI thread).
/// Document contents are never logged.
/// </summary>
public sealed class ProfileContextService
{
    public const int DefaultTokenBudget = 12_000;

    private readonly Dictionary<string, DerivedDocument> _cache = new(StringComparer.Ordinal);
    private long _version;
    private bool _enabledPreference = true;

    // ---- draft ----
    public string ResumeText { get; private set; } = "";
    public string ResumeSource { get; private set; } = "";
    public string JobDescriptionText { get; private set; } = "";
    public string JobDescriptionSource { get; private set; } = "";
    public string AdditionalText { get; private set; } = "";
    public bool IncludeResume { get; private set; } = true;
    public bool IncludeJobDescription { get; private set; } = true;
    public bool IncludeAdditional { get; private set; } = true;

    public AppliedProfile Applied { get; private set; } = AppliedProfile.Empty;

    /// <summary>Number of derived-context builds performed (exposed for cache tests and diagnostics).</summary>
    public int DerivedBuildCount { get; private set; }
    public int CachedDocumentCount => _cache.Count;

    /// <summary>Raised (on the caller's thread) whenever the applied snapshot changes.</summary>
    public event Action<AppliedProfile>? AppliedChanged;
    /// <summary>Raised whenever the draft changes.</summary>
    public event Action? DraftChanged;

    public bool HasUnappliedChanges
    {
        get
        {
            var target = BuildSections(peekOnly: true);
            var current = Applied.Sections;
            if (target.Count != current.Count) return true;
            for (int i = 0; i < target.Count; i++)
            {
                if (target[i].Kind != current[i].Kind || target[i].Hash != current[i].Derived.Hash || target[i].Source != current[i].SourceLabel) return true;
            }
            return false;
        }
    }

    public void SetText(ProfileSectionKind kind, string text, string? sourceLabel = null)
    {
        text ??= "";
        switch (kind)
        {
            case ProfileSectionKind.Resume:
                ResumeText = text;
                ResumeSource = sourceLabel ?? EditedLabel(ResumeSource, text);
                break;
            case ProfileSectionKind.JobDescription:
                JobDescriptionText = text;
                JobDescriptionSource = sourceLabel ?? EditedLabel(JobDescriptionSource, text);
                break;
            default:
                AdditionalText = text;
                break;
        }
        DraftChanged?.Invoke();
    }

    public void SetInclude(ProfileSectionKind kind, bool include)
    {
        switch (kind)
        {
            case ProfileSectionKind.Resume: IncludeResume = include; break;
            case ProfileSectionKind.JobDescription: IncludeJobDescription = include; break;
            default: IncludeAdditional = include; break;
        }
        DraftChanged?.Invoke();
    }

    /// <summary>Applies the current draft as a new versioned snapshot. Only changed text is re-derived.</summary>
    public AppliedProfile Apply()
    {
        var sections = BuildSections(peekOnly: false)
            .Select(s => new ProfileSection { Kind = s.Kind, SourceLabel = s.Source, Text = s.Text, Derived = GetOrDerive(s.Text, s.Hash) })
            .ToList();
        var result = Publish(_enabledPreference, sections);
        PurgeCache();
        return result;
    }

    /// <summary>The user's "Use profile context in answers" choice (applies immediately).</summary>
    public bool EnabledPreference => _enabledPreference;

    /// <summary>Turns profile context on or off immediately (no Apply needed). Unapplied edits stay unapplied.</summary>
    public AppliedProfile SetEnabled(bool enabled)
    {
        _enabledPreference = enabled;
        if (Applied.Enabled == enabled) return Applied;
        return Publish(enabled, Applied.Sections);
    }

    /// <summary>
    /// Removes a document everywhere at once: the draft text, the applied snapshot (new version) and its derived cache.
    /// Other applied sections keep their applied text (unapplied edits elsewhere are not applied implicitly).
    /// </summary>
    public AppliedProfile Remove(ProfileSectionKind kind)
    {
        switch (kind)
        {
            case ProfileSectionKind.Resume: ResumeText = ""; ResumeSource = ""; break;
            case ProfileSectionKind.JobDescription: JobDescriptionText = ""; JobDescriptionSource = ""; break;
            default: AdditionalText = ""; break;
        }
        DraftChanged?.Invoke();
        var remaining = Applied.Sections.Where(s => s.Kind != kind).ToList();
        var result = Publish(Applied.Enabled, remaining);
        PurgeCache();
        return result;
    }

    /// <summary>Clears everything (draft, applied, caches).</summary>
    public AppliedProfile ClearAll()
    {
        ResumeText = ResumeSource = JobDescriptionText = JobDescriptionSource = AdditionalText = "";
        DraftChanged?.Invoke();
        var result = Publish(_enabledPreference, Array.Empty<ProfileSection>());
        PurgeCache();
        return result;
    }

    public PersistedProfile ToPersisted()
    {
        var a = Applied;
        return new PersistedProfile
        {
            ResumeText = a.Get(ProfileSectionKind.Resume)?.Text ?? "",
            ResumeSource = a.Get(ProfileSectionKind.Resume)?.SourceLabel ?? "",
            JobDescriptionText = a.Get(ProfileSectionKind.JobDescription)?.Text ?? "",
            JobDescriptionSource = a.Get(ProfileSectionKind.JobDescription)?.SourceLabel ?? "",
            AdditionalText = a.Get(ProfileSectionKind.AdditionalBackground)?.Text ?? "",
            Enabled = a.Enabled,
            IncludeResume = IncludeResume,
            IncludeJobDescription = IncludeJobDescription,
            IncludeAdditional = IncludeAdditional,
        };
    }

    /// <summary>Loads a persisted profile into the draft and applies it.</summary>
    public AppliedProfile Load(PersistedProfile p)
    {
        ResumeText = p.ResumeText ?? "";
        ResumeSource = string.IsNullOrEmpty(p.ResumeSource) ? (ResumeText.Length > 0 ? "Saved text" : "") : p.ResumeSource;
        JobDescriptionText = p.JobDescriptionText ?? "";
        JobDescriptionSource = string.IsNullOrEmpty(p.JobDescriptionSource) ? (JobDescriptionText.Length > 0 ? "Saved text" : "") : p.JobDescriptionSource;
        AdditionalText = p.AdditionalText ?? "";
        IncludeResume = p.IncludeResume;
        IncludeJobDescription = p.IncludeJobDescription;
        IncludeAdditional = p.IncludeAdditional;
        DraftChanged?.Invoke();
        var sections = BuildSections(false)
            .Select(s => new ProfileSection { Kind = s.Kind, SourceLabel = s.Source, Text = s.Text, Derived = GetOrDerive(s.Text, s.Hash) })
            .ToList();
        _enabledPreference = p.Enabled;
        var result = Publish(p.Enabled, sections);
        PurgeCache();
        return result;
    }

    /// <summary>
    /// Builds the profile part of a prompt from one snapshot. Everything is included verbatim when it fits the token budget;
    /// otherwise long documents contribute their verbatim outline plus the most relevant original excerpts, and every omission
    /// is stated explicitly in the prompt (never silently truncated). Returns null when context is off or empty.
    /// </summary>
    public static ProfilePromptContext? BuildPromptContext(AppliedProfile snapshot, string question, IReadOnlyList<string>? recentContext, int tokenBudget)
    {
        var sections = snapshot.ActiveSections;
        if (sections.Count == 0) return null;
        tokenBudget = Math.Max(1500, tokenBudget);

        int total = sections.Sum(s => s.EstimatedTokens);
        if (total <= tokenBudget)
        {
            var full = sections.Select(s => new ProfilePromptBlock(s.Kind, s.SourceLabel, "full", s.Text, 0, Array.Empty<string>())).ToList();
            return new ProfilePromptContext(snapshot.Version, full, total, false);
        }

        // Budget split: short sections (typically the additional background) stay verbatim; the rest share what is left,
        // weighted towards the resume (personal facts) over the JD (employer requirements).
        var blocks = new List<ProfilePromptBlock>();
        int remaining = tokenBudget;
        var longSections = new List<ProfileSection>();
        foreach (var s in sections)
        {
            if (s.EstimatedTokens <= tokenBudget / 4)
            {
                blocks.Add(new ProfilePromptBlock(s.Kind, s.SourceLabel, "full", s.Text, 0, Array.Empty<string>()));
                remaining -= s.EstimatedTokens;
            }
            else longSections.Add(s);
        }

        var query = ExcerptRetriever.Terms(question + " " + string.Join(" ", recentContext?.TakeLast(3) ?? Array.Empty<string>()));
        bool personal = ExcerptRetriever.IsPersonalQuestion(question);
        double weightSum = longSections.Sum(Weight);
        int used = tokenBudget - remaining;
        foreach (var s in longSections)
        {
            int share = (int)(remaining * (Weight(s) / weightSum));
            if (s.EstimatedTokens <= share)
            {
                blocks.Add(new ProfilePromptBlock(s.Kind, s.SourceLabel, "full", s.Text, 0, Array.Empty<string>()));
                used += s.EstimatedTokens;
                continue;
            }
            var block = SelectExcerpts(s, query, personal, share);
            blocks.Add(block);
            used += TokenEstimator.Estimate(block.Text);
        }

        var ordered = blocks.OrderBy(b => b.Kind).ToList();
        return new ProfilePromptContext(snapshot.Version, ordered, used, ordered.Any(b => b.Mode != "full"));

        static double Weight(ProfileSection s) => s.Kind switch
        {
            ProfileSectionKind.Resume => 0.6,
            ProfileSectionKind.JobDescription => 0.4,
            _ => 0.3,
        };
    }

    private static ProfilePromptBlock SelectExcerpts(ProfileSection s, IReadOnlyList<string> query, bool personal, int budget)
    {
        var d = s.Derived;
        var sb = new StringBuilder();
        string outline = d.Outline;
        int outlineBudget = (int)(budget * 0.45);
        if (d.OutlineTokens > outlineBudget)
        {
            // Keep the headings and dated lines verbatim; drop the rest of the outline lines and say so.
            var kept = outline.Split('\n').Where(l => l.StartsWith("## ", StringComparison.Ordinal) || DocumentDeriver.DateRegex().IsMatch(l)).ToList();
            var shortened = new StringBuilder();
            foreach (var l in kept)
            {
                if (TokenEstimator.Estimate(shortened.ToString() + l) > outlineBudget) break;
                shortened.Append(l).Append('\n');
            }
            outline = shortened.ToString().TrimEnd() + "\n(outline shortened to headings and dated lines)";
        }
        sb.Append("OUTLINE (verbatim key lines):\n").Append(outline).Append("\n\nRELEVANT EXCERPTS (verbatim):\n");

        int left = budget - TokenEstimator.Estimate(sb.ToString());
        var ranked = d.Chunks
            .Select(c => (Chunk: c, Score: ExcerptRetriever.Score(c, query, personal)))
            .OrderByDescending(x => x.Score).ThenBy(x => x.Chunk.Index).ToList();
        var chosen = new List<ProfileChunk>();
        foreach (var (chunk, _) in ranked)
        {
            if (chunk.EstimatedTokens > left) continue;
            chosen.Add(chunk);
            left -= chunk.EstimatedTokens;
        }
        foreach (var c in chosen.OrderBy(c => c.Index)) sb.Append(c.Text).Append("\n…\n");

        var omitted = d.Chunks.Where(c => !chosen.Contains(c)).ToList();
        var omittedHeadings = omitted.Select(c => c.Heading).Distinct().ToList();
        if (omitted.Count > 0)
        {
            sb.Append($"[NOTE: {omitted.Count} other excerpt(s) of this document were not included because of length " +
                      $"(sections: {string.Join(", ", omittedHeadings)}). If a needed fact is not shown here, say it may be in the omitted part rather than guessing.]");
        }
        return new ProfilePromptBlock(s.Kind, s.SourceLabel, "outline+excerpts", sb.ToString().Trim(), omitted.Count, omittedHeadings);
    }

    private AppliedProfile Publish(bool enabled, IReadOnlyList<ProfileSection> sections)
    {
        Applied = new AppliedProfile { Version = ++_version, Enabled = enabled, Sections = sections };
        AppliedChanged?.Invoke(Applied);
        return Applied;
    }

    private List<(ProfileSectionKind Kind, string Text, string Source, string Hash)> BuildSections(bool peekOnly)
    {
        var list = new List<(ProfileSectionKind, string, string, string)>();
        void Add(ProfileSectionKind kind, bool include, string text, string source)
        {
            var t = (text ?? "").Trim();
            if (!include || t.Length == 0) return;
            list.Add((kind, t, string.IsNullOrWhiteSpace(source) ? "Typed text" : source, DocumentDeriver.Hash(t)));
        }
        Add(ProfileSectionKind.Resume, IncludeResume, ResumeText, ResumeSource);
        Add(ProfileSectionKind.JobDescription, IncludeJobDescription, JobDescriptionText, JobDescriptionSource);
        Add(ProfileSectionKind.AdditionalBackground, IncludeAdditional, AdditionalText, "Typed text");
        return list;
    }

    private DerivedDocument GetOrDerive(string text, string hash)
    {
        if (_cache.TryGetValue(hash, out var cached)) return cached;
        var derived = DocumentDeriver.Derive(text);
        DerivedBuildCount++;
        _cache[hash] = derived;
        return derived;
    }

    /// <summary>Drops derived data that is no longer referenced by the applied snapshot.</summary>
    private void PurgeCache()
    {
        var keep = Applied.Sections.Select(s => s.Derived.Hash).ToHashSet(StringComparer.Ordinal);
        foreach (var key in _cache.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            // Keep entries for unchanged draft text so re-applying does not rebuild them.
            if (IsDraftHash(key)) continue;
            _cache.Remove(key);
        }
    }

    private bool IsDraftHash(string hash) =>
        DocumentDeriver.Hash(ResumeText.Trim()) == hash || DocumentDeriver.Hash(JobDescriptionText.Trim()) == hash || DocumentDeriver.Hash(AdditionalText.Trim()) == hash;

    private static string EditedLabel(string current, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        if (string.IsNullOrWhiteSpace(current)) return "Typed text";
        return current.EndsWith(" (edited)", StringComparison.Ordinal) || current == "Typed text" || current == "Pasted text" ? current : current + " (edited)";
    }
}
