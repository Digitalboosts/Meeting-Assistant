using System.Text;
using System.Text.Json;

namespace MeetingAssistant.Core.Gemini;

/// <summary>Token usage reported by Gemini (actual values, not estimates).</summary>
public sealed record UsageInfo(long InputTokens, long OutputTokens, long ThoughtTokens, long AudioInputTokens, long TotalTokens)
{
    public static readonly UsageInfo Empty = new(0, 0, 0, 0, 0);

    public UsageInfo Add(UsageInfo other) => new(
        InputTokens + other.InputTokens, OutputTokens + other.OutputTokens, ThoughtTokens + other.ThoughtTokens,
        AudioInputTokens + other.AudioInputTokens, TotalTokens + other.TotalTokens);
}

public sealed record InteractionResult(string Text, string? Status, UsageInfo? Usage, string? InteractionId);

public abstract record StreamEvent;
public sealed record StreamTextDelta(string Text) : StreamEvent;
public sealed record StreamCompleted(string? Status, UsageInfo? Usage) : StreamEvent;
public sealed record StreamError(string? Code, string? Message) : StreamEvent;

/// <summary>
/// Parses Interactions API responses (POST /v1beta/interactions) as documented on 2026-10-03:
/// non-streaming objects carry <c>steps[]</c> of type <c>model_output</c> with <c>content[]</c> text parts;
/// streaming uses SSE events with <c>event_type</c> (step.start, step.delta, step.stop, interaction.completed, error).
/// Thought steps / thought summaries are ignored.
/// </summary>
public static class InteractionParser
{
    public static InteractionResult ParseInteraction(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new GeminiException(GeminiErrorKind.MalformedResponse, "Gemini returned a response that is not valid JSON.", inner: ex);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new GeminiException(GeminiErrorKind.MalformedResponse, "Gemini returned an unexpected response shape.");

            if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
                throw GeminiErrorMapper.FromStreamError(GetString(err, "code"), GetString(err, "message"), GetString(root, "model"));

            string? status = GetString(root, "status");
            var usage = root.TryGetProperty("usage", out var u) ? ParseUsage(u) : null;
            string text = ExtractText(root);

            if (status == "failed")
                throw new GeminiException(GeminiErrorKind.ServerError, "Gemini reported that the interaction failed.");
            if (!HasRecognisedOutput(root) && status is null)
                throw new GeminiException(GeminiErrorKind.MalformedResponse, "Gemini response did not contain any output or status.");

            return new InteractionResult(text, status, usage, GetString(root, "id"));
        }
    }

    private static bool HasRecognisedOutput(JsonElement root) =>
        root.TryGetProperty("steps", out _) || root.TryGetProperty("outputs", out _) || root.TryGetProperty("output_text", out _);

    private static string ExtractText(JsonElement root)
    {
        if (root.TryGetProperty("output_text", out var ot) && ot.ValueKind == JsonValueKind.String)
            return ot.GetString() ?? "";

        var sb = new StringBuilder();
        if (root.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array)
        {
            foreach (var step in steps.EnumerateArray())
            {
                var type = GetString(step, "type");
                if (type is not null and not "model_output") continue;
                AppendTextContent(step, "content", sb);
            }
        }
        else if (root.TryGetProperty("outputs", out var outputs) && outputs.ValueKind == JsonValueKind.Array)
        {
            foreach (var o in outputs.EnumerateArray())
            {
                if (GetString(o, "type") == "text") sb.Append(GetString(o, "text"));
            }
        }
        return sb.ToString();
    }

    private static void AppendTextContent(JsonElement parent, string property, StringBuilder sb)
    {
        if (!parent.TryGetProperty(property, out var content)) return;
        if (content.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in content.EnumerateArray())
            {
                if (GetString(c, "type") is "text" or null && c.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                    sb.Append(t.GetString());
            }
        }
        else if (content.ValueKind == JsonValueKind.Object && GetString(content, "type") == "text")
        {
            sb.Append(GetString(content, "text"));
        }
    }

    public static UsageInfo? ParseUsage(JsonElement u)
    {
        if (u.ValueKind != JsonValueKind.Object) return null;
        long audio = 0;
        if (u.TryGetProperty("input_tokens_by_modality", out var mods) && mods.ValueKind == JsonValueKind.Array)
        {
            foreach (var m in mods.EnumerateArray())
            {
                if (GetString(m, "modality") is "audio" or "AUDIO") audio += GetLong(m, "tokens");
            }
        }
        long input = GetLong(u, "total_input_tokens");
        long output = GetLong(u, "total_output_tokens");
        long thought = GetLong(u, "total_thought_tokens");
        long total = GetLong(u, "total_tokens");
        if (total == 0) total = input + output + thought;
        return new UsageInfo(input, output, thought, audio, total);
    }

    /// <summary>Tracks step types across a single SSE stream so only model_output text is surfaced.</summary>
    public sealed class StreamState
    {
        internal readonly Dictionary<int, string> StepTypes = new();
    }

    /// <summary>Parses the JSON payload of one SSE "data:" event. Returns null for events with no client-visible effect.</summary>
    public static StreamEvent? ParseStreamEvent(string data, StreamState state)
    {
        if (string.IsNullOrWhiteSpace(data) || data.Trim() == "[DONE]") return null;
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(data);
        }
        catch (JsonException ex)
        {
            throw new GeminiException(GeminiErrorKind.MalformedResponse, "Gemini sent a malformed streaming event.", inner: ex);
        }

        using (doc)
        {
            var root = doc.RootElement;
            string? eventType = GetString(root, "event_type");
            switch (eventType)
            {
                case "step.start":
                {
                    int index = (int)GetLong(root, "index");
                    string type = root.TryGetProperty("step", out var step) ? GetString(step, "type") ?? "model_output" : "model_output";
                    state.StepTypes[index] = type;
                    return null;
                }
                case "step.delta":
                {
                    int index = (int)GetLong(root, "index");
                    if (state.StepTypes.TryGetValue(index, out var stepType) && stepType != "model_output") return null;
                    if (!root.TryGetProperty("delta", out var delta)) return null;
                    if (GetString(delta, "type") != "text") return null; // thought_summary, thought_signature, etc.
                    var text = GetString(delta, "text");
                    return string.IsNullOrEmpty(text) ? null : new StreamTextDelta(text);
                }
                case "interaction.completed":
                {
                    if (root.TryGetProperty("interaction", out var inter))
                    {
                        var usage = inter.TryGetProperty("usage", out var u) ? ParseUsage(u) : null;
                        return new StreamCompleted(GetString(inter, "status"), usage);
                    }
                    return new StreamCompleted(null, null);
                }
                case "error":
                {
                    if (root.TryGetProperty("error", out var err))
                        return new StreamError(GetString(err, "code"), GetString(err, "message"));
                    return new StreamError(null, null);
                }
                default:
                    return null; // interaction.created, interaction.status_update, step.stop, unknown future events
            }
        }
    }

    internal static string? GetString(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    internal static long GetLong(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return 0;
        return v.ValueKind switch
        {
            JsonValueKind.Number when v.TryGetInt64(out var l) => l,
            JsonValueKind.String when long.TryParse(v.GetString(), out var s) => s,
            _ => 0,
        };
    }
}

/// <summary>Minimal Server-Sent Events reader (text/event-stream) yielding the data payload of each event.</summary>
public static class SseReader
{
    public static async IAsyncEnumerable<string> ReadEventsAsync(Stream stream, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var data = new StringBuilder();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null)
            {
                if (data.Length > 0) yield return data.ToString();
                yield break;
            }
            if (line.Length == 0)
            {
                if (data.Length > 0)
                {
                    yield return data.ToString();
                    data.Clear();
                }
                continue;
            }
            if (line.StartsWith(':')) continue; // comment / keep-alive
            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                var payload = line.Length > 5 && line[5] == ' ' ? line[6..] : line[5..];
                if (data.Length > 0) data.Append('\n');
                data.Append(payload);
            }
            // "event:", "id:" and "retry:" fields are not needed: event_type is inside the JSON payload.
        }
    }
}
