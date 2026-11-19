using System.Text;
using System.Text.Json.Nodes;

namespace MeetingAssistant.Core.Gemini;

public sealed record AnswerResult(string Text, UsageInfo? Usage, string Model, bool Truncated);

public interface IAnswerGenerator
{
    /// <summary>Streams an answer. <paramref name="onDelta"/> receives text increments (on a background thread).</summary>
    Task<AnswerResult> GenerateAsync(AnswerRequest request, Action<string> onDelta, CancellationToken ct);
}

/// <summary>Streams answers from the Interactions API (stream=true, SSE) with store=false.</summary>
public sealed class GeminiAnswerService : IAnswerGenerator
{
    private readonly GeminiRestClient _client;
    private readonly TimeSpan _firstByteTimeout;
    private readonly TimeSpan _totalTimeout;
    private readonly TimeSpan _idleTimeout;

    public GeminiAnswerService(GeminiRestClient client, TimeSpan? firstByteTimeout = null, TimeSpan? totalTimeout = null, TimeSpan? idleTimeout = null)
    {
        _client = client;
        _firstByteTimeout = firstByteTimeout ?? TimeSpan.FromSeconds(30);
        _totalTimeout = totalTimeout ?? TimeSpan.FromSeconds(120);
        _idleTimeout = idleTimeout ?? TimeSpan.FromSeconds(30);
    }

    public static JsonObject BuildRequest(AnswerRequest request, bool stream)
    {
        var body = new JsonObject
        {
            ["model"] = request.Model,
            ["system_instruction"] = PromptBuilder.BuildSystemInstruction(request.Language, request.Length, request.Profile is { Blocks.Count: > 0 }),
            ["input"] = PromptBuilder.BuildInput(request),
            ["stream"] = stream,
            ["store"] = false,
        };
        if (!string.IsNullOrWhiteSpace(request.ThinkingLevel))
            body["generation_config"] = new JsonObject { ["thinking_level"] = request.ThinkingLevel };
        return body;
    }

    public async Task<AnswerResult> GenerateAsync(AnswerRequest request, Action<string> onDelta, CancellationToken ct)
    {
        using var totalCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        totalCts.CancelAfter(_totalTimeout);

        using var response = await _client.PostStreamAsync("interactions", BuildRequest(request, stream: true), _firstByteTimeout,
            new RetryPolicy { MaxAttempts = 2 }, request.Model, "answer", totalCts.Token).ConfigureAwait(false);

        var text = new StringBuilder();
        UsageInfo? usage = null;
        string? finalStatus = null;
        bool completed = false;
        var state = new InteractionParser.StreamState();

        using var idleCts = CancellationTokenSource.CreateLinkedTokenSource(totalCts.Token);
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(totalCts.Token).ConfigureAwait(false);
            idleCts.CancelAfter(_idleTimeout);
            await foreach (var data in SseReader.ReadEventsAsync(stream, idleCts.Token).ConfigureAwait(false))
            {
                idleCts.CancelAfter(_idleTimeout);
                var ev = InteractionParser.ParseStreamEvent(data, state);
                switch (ev)
                {
                    case StreamTextDelta d:
                        text.Append(d.Text);
                        onDelta(d.Text);
                        break;
                    case StreamCompleted c:
                        usage = c.Usage;
                        finalStatus = c.Status;
                        completed = true;
                        break;
                    case StreamError e:
                        throw GeminiErrorMapper.FromStreamError(e.Code, e.Message, request.Model);
                }
                if (completed) break;
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or HttpRequestException)
        {
            if (ct.IsCancellationRequested) throw new GeminiException(GeminiErrorKind.Cancelled, "Answer generation cancelled.", inner: ex);
            throw new GeminiException(GeminiErrorKind.StreamInterrupted,
                text.Length > 0
                    ? "The answer stream was interrupted; the partial answer is shown. Use Regenerate to try again."
                    : "The answer stream was interrupted before any text arrived. Use Regenerate to try again.",
                requestMayHaveBeenProcessed: true, inner: ex);
        }

        if (!completed)
        {
            throw new GeminiException(GeminiErrorKind.StreamInterrupted,
                "The answer stream ended unexpectedly before completion. Use Regenerate to try again.", requestMayHaveBeenProcessed: true);
        }

        if (finalStatus == "failed")
            throw new GeminiException(GeminiErrorKind.ServerError, "Gemini reported that answer generation failed.", requestMayHaveBeenProcessed: true);

        if (text.Length == 0)
        {
            throw new GeminiException(GeminiErrorKind.SafetyBlocked,
                finalStatus == "incomplete"
                    ? "Gemini stopped before producing any answer text (status: incomplete). Try again or choose a lower thinking level."
                    : "Gemini returned an empty answer (possibly filtered). Rephrase the question and try again.");
        }

        return new AnswerResult(text.ToString(), usage, request.Model, Truncated: finalStatus == "incomplete");
    }
}
