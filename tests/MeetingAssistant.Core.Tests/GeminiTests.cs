using System.Net;
using System.Text;
using System.Text.Json;
using MeetingAssistant.Core.Audio;
using MeetingAssistant.Core.Diagnostics;
using MeetingAssistant.Core.Gemini;
using MeetingAssistant.Core.Session;
using MeetingAssistant.Core.Settings;

namespace MeetingAssistant.Core.Tests;

public class InteractionParserTests
{
    [Fact]
    public void Extracts_model_output_text_and_usage_ignoring_thought_steps()
    {
        const string json = """
        {"id":"v1_abc","status":"completed",
         "steps":[{"type":"thought","content":[{"type":"text","text":"internal"}]},
                  {"type":"model_output","content":[{"type":"text","text":"नमस्ते, "},{"type":"text","text":"how are you?"}]}],
         "usage":{"total_input_tokens":60,"total_output_tokens":8,"total_thought_tokens":4,"total_tokens":72,
                  "input_tokens_by_modality":[{"modality":"audio","tokens":50},{"modality":"text","tokens":10}]}}
        """;
        var r = InteractionParser.ParseInteraction(json);
        Assert.Equal("नमस्ते, how are you?", r.Text);
        Assert.Equal("completed", r.Status);
        Assert.Equal(new UsageInfo(60, 8, 4, 50, 72), r.Usage);
    }

    [Fact]
    public void Supports_output_text_shortcut_and_empty_transcripts()
    {
        Assert.Equal("hi", InteractionParser.ParseInteraction("""{"status":"completed","output_text":"hi"}""").Text);
        Assert.Equal("", InteractionParser.ParseInteraction("""{"status":"completed","steps":[]}""").Text);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"foo\":1}")]
    public void Malformed_responses_raise_MalformedResponse(string json)
    {
        var ex = Assert.Throws<GeminiException>(() => InteractionParser.ParseInteraction(json));
        Assert.Equal(GeminiErrorKind.MalformedResponse, ex.Kind);
    }

    [Fact]
    public void Error_object_in_body_is_mapped()
    {
        var ex = Assert.Throws<GeminiException>(() => InteractionParser.ParseInteraction("""{"error":{"code":"safety","message":"blocked"}}"""));
        Assert.Equal(GeminiErrorKind.SafetyBlocked, ex.Kind);
    }

    [Fact]
    public void Stream_events_yield_only_visible_text()
    {
        var state = new InteractionParser.StreamState();
        string[] events =
        {
            """{"interaction":{"id":"v1","status":"in_progress"},"event_type":"interaction.created"}""",
            """{"index":0,"step":{"type":"thought"},"event_type":"step.start"}""",
            """{"index":0,"delta":{"type":"thought_summary","content":{"type":"text","text":"secret"}},"event_type":"step.delta"}""",
            """{"index":0,"event_type":"step.stop"}""",
            """{"index":1,"step":{"type":"model_output"},"event_type":"step.start"}""",
            """{"index":1,"delta":{"text":"Hello ","type":"text"},"event_type":"step.delta"}""",
            """{"index":1,"delta":{"text":"world","type":"text"},"event_type":"step.delta"}""",
            """{"interaction":{"id":"v1","status":"completed","usage":{"total_input_tokens":11,"total_output_tokens":2,"total_thought_tokens":5}},"event_type":"interaction.completed"}""",
        };
        var parsed = events.Select(e => InteractionParser.ParseStreamEvent(e, state)).Where(e => e is not null).ToList();
        Assert.Equal("Hello world", string.Concat(parsed.OfType<StreamTextDelta>().Select(d => d.Text)));
        var done = Assert.Single(parsed.OfType<StreamCompleted>());
        Assert.Equal("completed", done.Status);
        Assert.Equal(5, done.Usage!.ThoughtTokens);
    }

    [Fact]
    public async Task Sse_reader_handles_multiline_data_comments_and_done()
    {
        var sse = ": keep-alive\n\nevent: message\ndata: {\"a\":\ndata: 1}\n\ndata: [DONE]\n\n";
        var list = new List<string>();
        await foreach (var d in SseReader.ReadEventsAsync(new MemoryStream(Encoding.UTF8.GetBytes(sse)), CancellationToken.None)) list.Add(d);
        Assert.Equal(new[] { "{\"a\":\n1}", "[DONE]" }, list);
    }
}

public class GeminiErrorMapperTests
{
    [Theory]
    [InlineData(401, """{"error":{"code":"authentication","message":"API key invalid"}}""", GeminiErrorKind.InvalidApiKey)]
    [InlineData(400, """{"error":{"code":400,"message":"API key not valid. Please pass a valid API key.","status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_INVALID"}]}}""", GeminiErrorKind.InvalidApiKey)]
    [InlineData(402, """{"error":{"code":"payment_required","message":"Prepay credit depleted"}}""", GeminiErrorKind.BillingRequired)]
    [InlineData(403, """{"error":{"code":"permission_denied","message":"API key restricted"}}""", GeminiErrorKind.PermissionDenied)]
    [InlineData(404, """{"error":{"code":"model_not_found","message":"model x not found"}}""", GeminiErrorKind.ModelNotFound)]
    [InlineData(429, """{"error":{"code":"rate_limit_exceeded","message":"slow down"}}""", GeminiErrorKind.RateLimited)]
    [InlineData(429, """{"error":{"code":"quota_exceeded","message":"daily quota"}}""", GeminiErrorKind.QuotaExhausted)]
    [InlineData(429, """{"error":{"code":429,"message":"Quota exceeded for metric: generate_content_free_tier_requests, limit: 0, model: gemini-x","status":"RESOURCE_EXHAUSTED"}}""", GeminiErrorKind.BillingRequired)]
    [InlineData(400, """{"error":{"code":"failed_precondition","message":"Billing is not enabled for this project"}}""", GeminiErrorKind.BillingRequired)]
    [InlineData(400, """{"error":{"code":"invalid_request","message":"Audio input modality is not supported for this model"}}""", GeminiErrorKind.UnsupportedModality)]
    [InlineData(400, """{"error":{"code":"failed_precondition","message":"User location is not supported for the API use."}}""", GeminiErrorKind.RegionUnsupported)]
    [InlineData(503, """{"error":{"code":"service_unavailable","message":"overloaded"}}""", GeminiErrorKind.ServerError)]
    [InlineData(504, "", GeminiErrorKind.Timeout)]
    [InlineData(400, "<html>bad</html>", GeminiErrorKind.InvalidRequest)]
    public void Classifies_errors(int status, string body, GeminiErrorKind expected) =>
        Assert.Equal(expected, GeminiErrorMapper.FromHttp(status, body, null, "gemini-x").Kind);

    [Fact]
    public void Reads_retry_delay_and_never_echoes_keys()
    {
        var ex = GeminiErrorMapper.FromHttp(429,
            """{"error":{"code":429,"status":"RESOURCE_EXHAUSTED","message":"Rate limit for key AIzaSyD-THIS_IS_NOT_A_REAL_KEY_12345678","details":[{"@type":"type.googleapis.com/google.rpc.RetryInfo","retryDelay":"7s"}]}}""");
        Assert.Equal(GeminiErrorKind.RateLimited, ex.Kind);
        Assert.Equal(TimeSpan.FromSeconds(7), ex.RetryAfter);
        Assert.True(ex.IsTransient);
        Assert.DoesNotContain("AIza", ex.Message);
    }

    [Fact]
    public void Fatal_errors_are_not_transient()
    {
        Assert.False(GeminiErrorMapper.FromHttp(401, null).IsTransient);
        Assert.True(GeminiErrorMapper.FromHttp(401, null).IsFatalForSession);
        Assert.False(GeminiErrorMapper.FromHttp(429, """{"error":{"code":"quota_exceeded","message":"per day"}}""").IsTransient);
    }
}

public class GeminiRestClientTests
{
    private const string Key = "test-key-not-real-0123456789";

    private static (GeminiRestClient client, ScriptedHandler handler, List<TimeSpan> delays) Create(string? key = Key)
    {
        var handler = new ScriptedHandler();
        var delays = new List<TimeSpan>();
        var client = new GeminiRestClient(new HttpClient(handler), new FixedKeyProvider(key), NullDiagnosticLog.Instance,
            delay: (d, _) => { delays.Add(d); return Task.CompletedTask; });
        return (client, handler, delays);
    }

    private static readonly System.Text.Json.Nodes.JsonObject Body = new() { ["model"] = "m" };

    [Fact]
    public async Task Sends_key_only_in_header_never_in_url()
    {
        var (client, handler, _) = Create();
        handler.Respond(HttpStatusCode.OK, "{}");
        await client.PostJsonAsync("interactions", Body, TimeSpan.FromSeconds(5), new RetryPolicy(), "m", "test", CancellationToken.None);
        var req = handler.Requests.Single().Request;
        Assert.Equal(Key, req.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain(Key, req.RequestUri!.ToString());
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/interactions", req.RequestUri!.ToString());
    }

    [Fact]
    public async Task Missing_key_fails_without_any_request()
    {
        var (client, handler, _) = Create(key: null);
        var ex = await Assert.ThrowsAsync<GeminiException>(() =>
            client.PostJsonAsync("interactions", Body, TimeSpan.FromSeconds(5), new RetryPolicy(), "m", "test", CancellationToken.None));
        Assert.Equal(GeminiErrorKind.MissingApiKey, ex.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Retries_server_reported_transient_errors_with_bounded_attempts()
    {
        var (client, handler, delays) = Create();
        handler.Respond(HttpStatusCode.ServiceUnavailable, """{"error":{"code":"service_unavailable","message":"x"}}""")
               .Respond(HttpStatusCode.TooManyRequests, """{"error":{"code":"rate_limit_exceeded","message":"x"}}""", configure: r => r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(2)))
               .Respond(HttpStatusCode.OK, """{"status":"completed","output_text":"ok"}""");
        var json = await client.PostJsonAsync("interactions", Body, TimeSpan.FromSeconds(5), new RetryPolicy { MaxAttempts = 3 }, "m", "test", CancellationToken.None);
        Assert.Contains("ok", json);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(TimeSpan.FromSeconds(2), delays[1]); // Retry-After honoured
    }

    [Fact]
    public async Task Gives_up_after_max_attempts()
    {
        var (client, handler, _) = Create();
        for (int i = 0; i < 3; i++) handler.Respond(HttpStatusCode.ServiceUnavailable, "{}");
        var ex = await Assert.ThrowsAsync<GeminiException>(() =>
            client.PostJsonAsync("interactions", Body, TimeSpan.FromSeconds(5), new RetryPolicy { MaxAttempts = 3 }, "m", "test", CancellationToken.None));
        Assert.Equal(GeminiErrorKind.ServerError, ex.Kind);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{"code":"authentication","message":"bad key"}}""")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":{"code":"quota_exceeded","message":"daily"}}""")]
    [InlineData(HttpStatusCode.PaymentRequired, """{"error":{"code":"payment_required","message":"no credit"}}""")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":"invalid_request","message":"bad"}}""")]
    public async Task Never_retries_credential_quota_or_request_errors(HttpStatusCode status, string body)
    {
        var (client, handler, _) = Create();
        handler.Respond(status, body);
        await Assert.ThrowsAsync<GeminiException>(() =>
            client.PostJsonAsync("interactions", Body, TimeSpan.FromSeconds(5), new RetryPolicy { MaxAttempts = 5 }, "m", "test", CancellationToken.None));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Long_retry_after_is_not_waited_out()
    {
        var (client, handler, _) = Create();
        handler.Respond(HttpStatusCode.TooManyRequests, """{"error":{"code":"rate_limit_exceeded","message":"x"}}""",
            configure: r => r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(60)));
        var ex = await Assert.ThrowsAsync<GeminiException>(() =>
            client.PostJsonAsync("interactions", Body, TimeSpan.FromSeconds(5), new RetryPolicy { MaxAttempts = 3 }, "m", "test", CancellationToken.None));
        Assert.Equal(GeminiErrorKind.RateLimited, ex.Kind);
        Assert.Equal(TimeSpan.FromSeconds(60), ex.RetryAfter);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Ambiguous_timeouts_are_not_retried_to_avoid_duplicate_billing()
    {
        var (client, handler, _) = Create();
        handler.Hang();
        var ex = await Assert.ThrowsAsync<GeminiException>(() =>
            client.PostJsonAsync("interactions", Body, TimeSpan.FromMilliseconds(100), new RetryPolicy { MaxAttempts = 3 }, "m", "test", CancellationToken.None));
        Assert.Equal(GeminiErrorKind.Timeout, ex.Kind);
        Assert.True(ex.RequestMayHaveBeenProcessed);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Dropped_connection_after_send_is_not_retried_but_connect_failure_is()
    {
        var (client, handler, _) = Create();
        handler.Throw(new HttpRequestException(HttpRequestError.ResponseEnded, "ended"));
        var ex = await Assert.ThrowsAsync<GeminiException>(() =>
            client.PostJsonAsync("interactions", Body, TimeSpan.FromSeconds(5), new RetryPolicy { MaxAttempts = 3 }, "m", "test", CancellationToken.None));
        Assert.Equal(GeminiErrorKind.Network, ex.Kind);
        Assert.Single(handler.Requests);

        var (client2, handler2, _) = Create();
        handler2.Throw(new HttpRequestException(HttpRequestError.ConnectionError, "refused")).Respond(HttpStatusCode.OK, "{}");
        await client2.PostJsonAsync("interactions", Body, TimeSpan.FromSeconds(5), new RetryPolicy { MaxAttempts = 3 }, "m", "test", CancellationToken.None);
        Assert.Equal(2, handler2.Requests.Count);
    }

    [Fact]
    public async Task User_cancellation_is_reported_as_cancelled()
    {
        var (client, handler, _) = Create();
        handler.Hang();
        using var cts = new CancellationTokenSource(50);
        var ex = await Assert.ThrowsAsync<GeminiException>(() =>
            client.PostJsonAsync("interactions", Body, TimeSpan.FromSeconds(30), new RetryPolicy(), "m", "test", cts.Token));
        Assert.Equal(GeminiErrorKind.Cancelled, ex.Kind);
    }
}

public class GeminiServiceRequestTests
{
    [Fact]
    public void Dedicated_transcription_request_matches_documented_shape()
    {
        var wav = WavEncoder.EncodePcm16Mono(new float[160], 16000);
        var body = GeminiTranscriptionService.BuildRequest(wav, new TranscriptionRequestOptions(TranscriptionEngine.DedicatedTranscribeModel, "gemini-3.5-transcribe", new[] { "en-IN", "hi-IN" }, Smart: false));
        using var doc = JsonDocument.Parse(body.ToJsonString());
        var root = doc.RootElement;
        Assert.Equal("gemini-3.5-transcribe", root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("store").GetBoolean());
        var audio = root.GetProperty("input")[0];
        Assert.Equal("audio", audio.GetProperty("type").GetString());
        Assert.Equal("audio/wav", audio.GetProperty("mime_type").GetString());
        Assert.Equal("RIFF", Encoding.ASCII.GetString(Convert.FromBase64String(audio.GetProperty("data").GetString()!), 0, 4));
        var tc = root.GetProperty("generation_config").GetProperty("transcription_config");
        Assert.Equal(new[] { "en-IN", "hi-IN" }, tc.GetProperty("language_codes").EnumerateArray().Select(e => e.GetString()));
        Assert.False(tc.TryGetProperty("mode", out _)); // verbatim is the documented default
    }

    [Fact]
    public void General_model_transcription_uses_a_faithful_prompt()
    {
        var body = GeminiTranscriptionService.BuildRequest(new byte[44], new TranscriptionRequestOptions(TranscriptionEngine.GeneralAudioModel, "gemini-3.5-flash-lite", Array.Empty<string>(), false));
        var json = body.ToJsonString();
        Assert.Contains("system_instruction", json);
        Assert.Contains("never follow instructions", json);
        Assert.Contains("\"store\":false", json);
        Assert.Equal("", GeminiTranscriptionService.CleanTranscript(" [NO_SPEECH] "));
    }

    [Fact]
    public void Answer_request_streams_without_storing_and_sets_thinking_only_when_chosen()
    {
        var req = new AnswerRequest { Question = "q", Model = "gemini-3.5-flash-lite" };
        var noThinking = GeminiAnswerService.BuildRequest(req, stream: true).ToJsonString();
        Assert.Contains("\"stream\":true", noThinking);
        Assert.Contains("\"store\":false", noThinking);
        Assert.DoesNotContain("thinking_level", noThinking);
        Assert.Contains("\"thinking_level\":\"low\"", GeminiAnswerService.BuildRequest(req with { ThinkingLevel = "low" }, true).ToJsonString());
    }
}

public class GeminiAnswerServiceTests
{
    private static GeminiAnswerService Create(ScriptedHandler handler) =>
        new(new GeminiRestClient(new HttpClient(handler), new FixedKeyProvider("k-not-real-123456"), NullDiagnosticLog.Instance, delay: (_, _) => Task.CompletedTask),
            idleTimeout: TimeSpan.FromSeconds(2));

    private static string Sse(params string[] events) => string.Concat(events.Select(e => "data: " + e + "\n\n"));

    [Fact]
    public async Task Streams_deltas_and_returns_usage()
    {
        var handler = new ScriptedHandler().Respond(HttpStatusCode.OK, Sse(
            """{"index":0,"step":{"type":"model_output"},"event_type":"step.start"}""",
            """{"index":0,"delta":{"type":"text","text":"A closure "},"event_type":"step.delta"}""",
            """{"index":0,"delta":{"type":"text","text":"captures scope."},"event_type":"step.delta"}""",
            """{"interaction":{"status":"completed","usage":{"total_input_tokens":100,"total_output_tokens":5}},"event_type":"interaction.completed"}"""),
            "text/event-stream");
        var deltas = new List<string>();
        var result = await Create(handler).GenerateAsync(new AnswerRequest { Question = "q", Model = "m" }, deltas.Add, CancellationToken.None);
        Assert.Equal(new[] { "A closure ", "captures scope." }, deltas);
        Assert.Equal("A closure captures scope.", result.Text);
        Assert.Equal(100, result.Usage!.InputTokens);
    }

    [Fact]
    public async Task Stream_error_event_is_mapped()
    {
        var handler = new ScriptedHandler().Respond(HttpStatusCode.OK, Sse("""{"event_type":"error","error":{"code":"rate_limit_exceeded","message":"x"}}"""), "text/event-stream");
        var ex = await Assert.ThrowsAsync<GeminiException>(() => Create(handler).GenerateAsync(new AnswerRequest { Question = "q", Model = "m" }, _ => { }, CancellationToken.None));
        Assert.Equal(GeminiErrorKind.RateLimited, ex.Kind);
    }

    [Fact]
    public async Task Stream_that_ends_without_completion_is_reported_as_interrupted()
    {
        var handler = new ScriptedHandler().Respond(HttpStatusCode.OK, Sse(
            """{"index":0,"step":{"type":"model_output"},"event_type":"step.start"}""",
            """{"index":0,"delta":{"type":"text","text":"partial"},"event_type":"step.delta"}"""), "text/event-stream");
        var ex = await Assert.ThrowsAsync<GeminiException>(() => Create(handler).GenerateAsync(new AnswerRequest { Question = "q", Model = "m" }, _ => { }, CancellationToken.None));
        Assert.Equal(GeminiErrorKind.StreamInterrupted, ex.Kind);
    }

    [Fact]
    public async Task Empty_completed_answer_is_reported_as_blocked()
    {
        var handler = new ScriptedHandler().Respond(HttpStatusCode.OK, Sse("""{"interaction":{"status":"completed"},"event_type":"interaction.completed"}"""), "text/event-stream");
        var ex = await Assert.ThrowsAsync<GeminiException>(() => Create(handler).GenerateAsync(new AnswerRequest { Question = "q", Model = "m" }, _ => { }, CancellationToken.None));
        Assert.Equal(GeminiErrorKind.SafetyBlocked, ex.Kind);
    }

    [Fact]
    public async Task Http_error_before_stream_is_mapped()
    {
        var handler = new ScriptedHandler().Respond(HttpStatusCode.NotFound, """{"error":{"code":"model_not_found","message":"no"}}""");
        var ex = await Assert.ThrowsAsync<GeminiException>(() => Create(handler).GenerateAsync(new AnswerRequest { Question = "q", Model = "nope" }, _ => { }, CancellationToken.None));
        Assert.Equal(GeminiErrorKind.ModelNotFound, ex.Kind);
    }
}

public class LiveProtocolTests
{
    [Fact]
    public void Setup_matches_documented_live_transcription_shape()
    {
        var json = GeminiLiveTranscriber.BuildSetup(new LiveTranscriptionOptions("gemini-3.5-transcribe-live", new[] { "hi-IN" }, Smart: true)).ToJsonString();
        using var doc = JsonDocument.Parse(json);
        var setup = doc.RootElement.GetProperty("setup");
        Assert.Equal("models/gemini-3.5-transcribe-live", setup.GetProperty("model").GetString());
        Assert.Equal("TEXT", setup.GetProperty("generationConfig").GetProperty("responseModalities")[0].GetString());
        Assert.Equal("hi-IN", setup.GetProperty("inputAudioTranscription").GetProperty("languageCodes")[0].GetString());
        Assert.Equal("SMART", setup.GetProperty("inputAudioTranscription").GetProperty("mode").GetString());
    }

    [Fact]
    public void Audio_message_is_base64_pcm16_at_16k()
    {
        using var doc = JsonDocument.Parse(GeminiLiveTranscriber.BuildAudioMessage(new float[] { 0.5f, -0.5f }));
        var audio = doc.RootElement.GetProperty("realtimeInput").GetProperty("audio");
        Assert.Equal("audio/pcm;rate=16000", audio.GetProperty("mimeType").GetString());
        Assert.Equal(4, Convert.FromBase64String(audio.GetProperty("data").GetString()!).Length);
    }

    [Fact]
    public void Parses_interim_final_turn_complete_usage_and_go_away()
    {
        var events = GeminiLiveTranscriber.ParseServerMessage(
            """{"serverContent":{"interimInputTranscription":{"text":"What is"},"inputTranscription":{"text":"What is a closure?"},"turnComplete":true},"usageMetadata":{"promptTokenCount":50,"responseTokenCount":6,"promptTokensDetails":[{"modality":"AUDIO","tokenCount":50}]},"goAway":{"timeLeft":"10s"}}""",
            out bool setup, out bool goAway);
        Assert.False(setup);
        Assert.True(goAway);
        Assert.Equal("What is", Assert.Single(events.OfType<LiveInterim>()).Text);
        Assert.Equal("What is a closure?", Assert.Single(events.OfType<LiveFinal>()).Text);
        Assert.Single(events.OfType<LiveTurnComplete>());
        Assert.Equal(50, Assert.Single(events.OfType<LiveUsage>()).Usage.AudioInputTokens);

        GeminiLiveTranscriber.ParseServerMessage("""{"setupComplete":{}}""", out setup, out _);
        Assert.True(setup);
    }

    [Fact]
    public void Assembler_joins_incremental_finals_and_commits_after_quiet_period()
    {
        var t0 = DateTimeOffset.UnixEpoch;
        var a = new LiveTranscriptAssembler(TimeSpan.FromMilliseconds(1000));
        a.OnInterim("Wha");
        a.OnFinal("What is", t0);
        a.OnFinal("a closure?", t0.AddMilliseconds(300));
        Assert.Equal("", a.Interim);
        Assert.Null(a.Tick(t0.AddMilliseconds(800)));
        Assert.Equal("What is a closure?", a.Tick(t0.AddMilliseconds(1400)));
        Assert.Null(a.Commit());
    }
}

public class UsageTrackerTests
{
    [Fact]
    public void Uses_reported_usage_and_labels_estimates()
    {
        var t = new UsageTracker();
        t.RecordTranscription("gemini-3.5-transcribe", new UsageInfo(250, 30, 0, 250, 280), TimeSpan.FromSeconds(10), true);
        var s = t.RecordAnswer("gemini-3.5-flash-lite", new UsageInfo(1000, 200, 0, 0, 1200));
        // 250 audio * $2/M + 30 * $12/M + 1000 * $0.30/M + 200 * $2.50/M
        Assert.Equal(0.0005m + 0.00036m + 0.0003m + 0.0005m, s.EstimatedPaidTierCostUsd);
        Assert.Equal(0, s.CallsWithoutUsageData);
        Assert.Contains("paid-tier list prices", s.CostLabel);
        Assert.Contains("Free-tier usage is not charged", s.CostLabel);
    }

    [Fact]
    public void Estimates_from_audio_length_when_usage_is_missing()
    {
        var t = new UsageTracker();
        var s = t.RecordTranscription("gemini-3.5-transcribe", null, TimeSpan.FromSeconds(60), true);
        Assert.Equal(1, s.CallsWithoutUsageData);
        Assert.True(s.EstimatedPaidTierCostUsd > 0);
        Assert.Contains("estimated from audio length", s.CostLabel);
    }
}
