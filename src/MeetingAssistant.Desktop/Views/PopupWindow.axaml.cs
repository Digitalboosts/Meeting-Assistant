using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using MeetingAssistant.Desktop.Platform;
using MeetingAssistant.Desktop.Services;

namespace MeetingAssistant.Desktop.Views;

public partial class PopupWindow : Window
{
    private readonly BackendClient _client;
    private readonly TokenStore _tokens;
    private readonly MeetingConfig _config;
    private readonly MeetingPipeline _pipeline;

    private readonly StringBuilder _answer = new();
    private string _currentQuestion = "";
    private bool _listening;

    public PopupWindow(BackendClient client, TokenStore tokens, string token, MeetingConfig config)
    {
        _client = client;
        _tokens = tokens;
        _config = config;
        InitializeComponent();

        _pipeline = new MeetingPipeline(client, token, config);
        _pipeline.Status += s => Ui(() => SetStatus(s, ok: true));
        _pipeline.Failed += s => Ui(() => SetStatus(s, ok: false));
        _pipeline.QuestionDetected += q => Ui(() => OnQuestion(q));
        _pipeline.AnswerStarted += q => Ui(() => BeginAnswer(q));
        _pipeline.AnswerDelta += d => Ui(() => AppendAnswer(d));
        _pipeline.AnswerFinished += err => Ui(() => FinishAnswer(err));

        Header.PointerPressed += (_, e) => BeginMoveDrag(e);
        Opened += (_, _) => OnOpened();
        Closed += (_, _) => _pipeline.Dispose();
    }

    private void OnOpened()
    {
        var noHide = Environment.GetEnvironmentVariable("MA_DEMO_NOHIDE") == "1";
        var hidden = !noHide && CaptureProtection.TryExcludeFromCapture(this);
        ProtectBadge.IsVisible = hidden;
        Console.WriteLine($"[popup] hiddenFromCapture={hidden} liveSupported={_pipeline.LiveSupported}");

        // Test harness: auto-close so an automated launch doesn't linger on screen.
        if (Environment.GetEnvironmentVariable("MA_DEMO") == "1")
            _ = System.Threading.Tasks.Task.Delay(9000).ContinueWith(_ => Dispatcher.UIThread.Post(Close));

        if (_pipeline.LiveSupported)
        {
            _listening = true;
            ListenToggle.Content = "Pause";
            _pipeline.Start();
        }
        else
        {
            ListenToggle.IsVisible = false;
            SetStatus("Type a question below to get an answer.", ok: true);
        }
    }

    private void OnQuestion(string q)
    {
        _currentQuestion = q;
        QuestionText.Text = q;
        // In manual mode, offer an explicit Answer button; auto mode answers on its own.
        AnswerBtn.IsVisible = !_config.AutoAnswer;
    }

    private void BeginAnswer(string q)
    {
        _currentQuestion = q;
        QuestionText.Text = q;
        AnswerBtn.IsVisible = false;
        _answer.Clear();
        AnswerText.Text = "";
        SetStatus("Answering…", ok: true);
    }

    private void AppendAnswer(string chunk)
    {
        _answer.Append(chunk);
        AnswerText.Text = _answer.ToString();
        AnswerScroll.ScrollToEnd();
    }

    private void FinishAnswer(string? err)
    {
        if (err is not null) SetStatus(err, ok: false);
        else SetStatus(_listening ? "Listening…" : "Ready", ok: true);
    }

    private void OnAnswerCurrent(object? sender, RoutedEventArgs e)
    {
        if (_currentQuestion.Length > 0) _ = _pipeline.TriggerAnswer(_currentQuestion);
    }

    private void OnAsk(object? sender, RoutedEventArgs e) => SubmitAsk();

    private void OnAskKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; SubmitAsk(); }
    }

    private void SubmitAsk()
    {
        var q = (AskBox.Text ?? "").Trim();
        if (q.Length == 0) return;
        AskBox.Text = "";
        BeginAnswer(q);
        _ = _pipeline.TriggerAnswer(q);
    }

    private void OnToggleListen(object? sender, RoutedEventArgs e)
    {
        if (!_pipeline.LiveSupported) return;
        if (_listening) { _pipeline.Stop(); _listening = false; ListenToggle.Content = "Resume"; }
        else { _pipeline.Start(); _listening = true; ListenToggle.Content = "Pause"; }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void SetStatus(string text, bool ok)
    {
        StatusText.Text = text;
        StatusDot.Fill = ok ? new SolidColorBrush(Color.Parse("#3ee6a8")) : new SolidColorBrush(Color.Parse("#ffc46b"));
    }

    private static void Ui(Action a) => Dispatcher.UIThread.Post(a);
}
