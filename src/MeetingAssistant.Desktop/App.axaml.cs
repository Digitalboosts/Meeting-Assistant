using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MeetingAssistant.Desktop.Services;
using MeetingAssistant.Desktop.Views;

namespace MeetingAssistant.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var client = new BackendClient(DesktopConfig.BackendUrl);
            var demoToken = Environment.GetEnvironmentVariable("MA_DEMO_TOKEN");
            if (!string.IsNullOrEmpty(demoToken))
            {
                // Test harness: open the Q&A popup directly with a known device token.
                desktop.MainWindow = new PopupWindow(client, new TokenStore(), demoToken, new MeetingConfig());
            }
            else
            {
                // Start at the sign-in window; it hands off to the Q&A popup on success.
                desktop.MainWindow = new LoginWindow(client, new TokenStore());
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
