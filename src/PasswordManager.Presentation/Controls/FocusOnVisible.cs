using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace PasswordManager.Presentation.Controls;

/// <summary>Moves keyboard focus into a newly displayed task without putting workflow logic in views.</summary>
public static class FocusOnVisible
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(FocusOnVisible), new PropertyMetadata(false, Changed));
    public static bool GetEnabled(DependencyObject obj) => (bool)obj.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject obj, bool value) => obj.SetValue(EnabledProperty, value);
    private static void Changed(DependencyObject obj, DependencyPropertyChangedEventArgs e)
    {
        if (obj is not FrameworkElement element) return;
        element.IsVisibleChanged -= VisibleChanged;
        if ((bool)e.NewValue) element.IsVisibleChanged += VisibleChanged;
    }
    private static void VisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!(bool)e.NewValue || sender is not FrameworkElement element) return;
        element.Dispatcher.BeginInvoke(() =>
        {
            if (element.IsVisible) element.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }, DispatcherPriority.Input);
    }
}
