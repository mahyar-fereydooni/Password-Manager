using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PasswordManager.Application.Abstractions;
using PasswordManager.Presentation.Controls;
using PasswordManager.Presentation.ViewModels;
using static PasswordManager.Presentation.Tests.ViewModelTests;

namespace PasswordManager.Presentation.Tests;

public class WpfViewTests
{
    [Fact]
    public void Views_render_at_supported_sizes_and_password_boxes_clear_on_lock()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { VerifyViews(); } catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "WPF smoke test timed out.");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private static void VerifyViews()
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app = new App(); app.InitializeComponent();
        using var fixture = new Fixture();
        fixture.Session.State = VaultState.NeedsSetup;
        var master = new FakeMaster();
        var unlock = new UnlockViewModel(fixture.Session, master, fixture.Runner);
        var change = new ChangeMasterPasswordViewModel(fixture.Session, master, fixture.Runner);
        using var model = new MainViewModel(fixture.Session, fixture.Runner, unlock, fixture.Vm, change, new UiDispatcher(Dispatcher.CurrentDispatcher), () => Task.CompletedTask);
        var window = new MainWindow(fixture.Session, model);
        var bindingErrors = new StringWriter(); var listener = new TextWriterTraceListener(bindingErrors);
        PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        try
        {
            window.Show(); Pump();
            Capture(window, "setup", 1080, 780);
            var masterBox = Descendants<PasswordBox>(window).Single(x => x.Name == "Master");
            masterBox.Password = "test secret"; Assert.Equal(11, unlock.Password.Length);
            unlock.Clear(); Assert.Equal("", masterBox.Password);
            fixture.Session.Set(VaultState.Locked); Pump(); Capture(window, "unlock", 820, 620);
            fixture.Session.Set(VaultState.Unlocked);
            PumpUntil(() => !fixture.Runner.IsBusy); Pump();
            Assert.Single(fixture.Vm.Credentials); Assert.Empty(fixture.Vm.Message);
            Capture(window, "vault", 1080, 780);
            var credentialList = Descendants<ListBox>(window).Single();
            credentialList.SelectedIndex = 0;
            PumpUntil(() => fixture.Vm.HasDetails && !fixture.Runner.IsBusy);
            var savedPassword = Descendants<TextBox>(window).Single(x => x.Name == "SavedPassword");
            Assert.False(savedPassword.IsVisible);
            Capture(window, "credential-details", 820, 620);
            fixture.Vm.RevealCommand.Execute(null);
            PumpUntil(() => savedPassword.IsVisible && !fixture.Runner.IsBusy);
            Assert.Equal("credential secret", savedPassword.Text);
            fixture.Vm.RevealCommand.Execute(null);
            Pump();
            Assert.False(savedPassword.IsVisible);
            Assert.Empty(savedPassword.Text);
            fixture.Vm.AddCommand.Execute(null); Pump(); Capture(window, "editor", 820, 620);
            var credentialBox = Descendants<PasswordBox>(window).Single(x => x.Name == "Password");
            var visibleBox = Descendants<TextBox>(window).Single(x => x.Name == "VisiblePassword");
            Assert.True(credentialBox.IsVisible); Assert.False(visibleBox.IsVisible);
            fixture.Vm.Editor.GeneratePasswordCommand.Execute(null);
            Pump();
            Assert.Equal(20, credentialBox.Password.Length);
            Assert.Equal(credentialBox.Password, visibleBox.Text);
            fixture.Vm.Editor.TogglePasswordVisibilityCommand.Execute(null);
            Pump();
            Assert.False(credentialBox.IsVisible); Assert.True(visibleBox.IsVisible);
            fixture.Vm.Editor.TogglePasswordVisibilityCommand.Execute(null);
            Pump();
            Assert.True(credentialBox.IsVisible); Assert.False(visibleBox.IsVisible);
            credentialBox.Password = "credential secret";
            model.ShowChangePasswordCommand.Execute(null); Pump(); Capture(window, "change-password", 820, 620);
            var currentBox = Descendants<PasswordBox>(window).Single(x => x.Name == "Current");
            Assert.False(Descendants<Views.VaultView>(window).Single().IsVisible);
            Assert.Same(currentBox, System.Windows.Input.Keyboard.FocusedElement);
            for (var tab = 0; tab < 12; tab++)
            {
                if (System.Windows.Input.Keyboard.FocusedElement is UIElement focused)
                    focused.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.Next));
                Pump();
                Assert.DoesNotContain(Descendants<UIElement>(Descendants<Views.VaultView>(window).Single()),
                    element => ReferenceEquals(element, System.Windows.Input.Keyboard.FocusedElement));
            }
            currentBox.Password = "master secret";
            fixture.Session.Set(VaultState.Disconnected); Pump();
            Assert.Equal("", currentBox.Password); Assert.Equal("", credentialBox.Password);
            Assert.False(change.IsOpen); Assert.Empty(fixture.Vm.Credentials);
            Capture(window, "disconnected", 820, 620);
            listener.Flush(); Assert.Equal("", bindingErrors.ToString());
        }
        finally
        {
            PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
            window.Close(); app.Shutdown();
        }
    }
    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    private static void PumpUntil(Func<bool> done)
    {
        var watch = Stopwatch.StartNew();
        while (!done() && watch.Elapsed < TimeSpan.FromSeconds(5)) { Pump(); Thread.Sleep(10); }
        Assert.True(done());
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T result) yield return result;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }
    private static void Capture(Window window, string name, int width, int height)
    {
        window.Width = width; window.Height = height; window.UpdateLayout(); Pump();
        var content = (FrameworkElement)window.Content;
        Assert.True(content.ActualWidth > 700); Assert.True(content.ActualHeight > 500);
        var target = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        target.Render(content);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(target));
        var directory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../artifacts/ui"));
        Directory.CreateDirectory(directory);
        using var stream = File.Create(Path.Combine(directory, name + ".png")); encoder.Save(stream);
    }
}
