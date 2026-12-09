using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PasswordManager.Application.Abstractions;
using PasswordManager.Presentation.Themes;
using PasswordManager.Presentation.ViewModels;

namespace PasswordManager.Presentation;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer idleTimer;
    private readonly MainViewModel model;
    public MainWindow(ISessionService session, MainViewModel model)
    {
        this.model = model;
        InitializeComponent();
        UpdateThemeToggleVisuals();
        DataContext = model;
        void Activity() { if (!model.Runner.IsBusy) session.NotifyActivity(); }
        PreviewKeyDown += (_, _) => Activity();
        PreviewMouseMove += (_, _) => Activity();
        PreviewMouseDown += (_, _) => Activity();
        PreviewMouseWheel += (_, _) => Activity();
        idleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        idleTimer.Tick += async (_, _) => await model.TickAsync();
        idleTimer.Start();
        Closed += (_, _) => { idleTimer.Stop(); model.Dispose(); };
    }

    private void OnThemeToggleClick(object sender, RoutedEventArgs e)
    {
        ThemeManager.Toggle();
        UpdateThemeToggleVisuals();
    }

    private void UpdateThemeToggleVisuals()
    {
        var isDark = ThemeManager.IsDark;
        ThemeToggleButton.ToolTip = isDark ? "Switch to light theme" : "Switch to dark theme";
        if (TryFindResource(isDark ? "SunGlyph" : "MoonGlyph") is Geometry glyph)
        {
            ThemeToggleIcon.Data = glyph;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Do not dispose the shared context or wipe its key in the middle of a write.
        if (model.Runner.IsBusy) e.Cancel = true;
        base.OnClosing(e);
    }
}
