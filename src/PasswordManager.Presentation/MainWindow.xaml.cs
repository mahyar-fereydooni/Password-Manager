using System.Windows;
using System.Windows.Threading;
using PasswordManager.Application.Abstractions;

namespace PasswordManager.Presentation;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer idleTimer;

    public MainWindow(ISessionService session)
    {
        InitializeComponent();
        PreviewKeyDown += (_, _) => session.NotifyActivity();
        PreviewMouseMove += (_, _) => session.NotifyActivity();
        PreviewMouseDown += (_, _) => session.NotifyActivity();
        PreviewMouseWheel += (_, _) => session.NotifyActivity();
        idleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        idleTimer.Tick += (_, _) => session.CheckIdleTimeout();
        idleTimer.Start();
        Closed += (_, _) => idleTimer.Stop();
    }
}
