using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MeetingAssistant.Desktop.Services;

namespace MeetingAssistant.Desktop.Views;

public partial class LoginWindow : Window
{
    private readonly BackendClient _client;
    private readonly TokenStore _tokens;

    public LoginWindow(BackendClient client, TokenStore tokens)
    {
        _client = client;
        _tokens = tokens;
        InitializeComponent();
        Opened += async (_, _) => await TryAutoLogin();
    }

    private async System.Threading.Tasks.Task TryAutoLogin()
    {
        var saved = _tokens.Load();
        if (saved is null) return;
        StatusText.Text = "Signing you in…";
        var cfg = await _client.GetConfigAsync(saved.Token);
        if (cfg is not null)
        {
            OpenPopup(saved.Token, cfg.Config);
        }
        else
        {
            _tokens.Clear();
            StatusText.Text = "Session expired — sign in again.";
        }
    }

    private async void OnSignIn(object? sender, RoutedEventArgs e)
    {
        ErrorText.IsVisible = false;
        SignInButton.IsEnabled = false;
        StatusText.Text = "Signing in…";
        try
        {
            var email = (EmailBox.Text ?? "").Trim();
            var pass = PasswordBox.Text ?? "";
            if (email.Length == 0 || pass.Length == 0)
            {
                ShowError("Enter your email and password.");
                return;
            }
            var res = await _client.LoginAsync(email, pass, $"Desktop ({System.Environment.MachineName})");
            if (!res.Ok || res.Token is null)
            {
                ShowError(res.Error ?? "Sign-in failed.");
                return;
            }
            _tokens.Save(res.Token, email);
            OpenPopup(res.Token, res.Config);
        }
        catch (System.Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            SignInButton.IsEnabled = true;
        }
    }

    private void ShowError(string msg)
    {
        ErrorText.Text = msg;
        ErrorText.IsVisible = true;
        StatusText.Text = "";
    }

    private void OpenPopup(string token, MeetingConfig config)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var popup = new PopupWindow(_client, _tokens, token, config);
            popup.Show();
            Close();
        });
    }
}
