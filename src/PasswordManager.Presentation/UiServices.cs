using System.Windows;
using System.Windows.Threading;
using PasswordManager.Presentation.ViewModels;

namespace PasswordManager.Presentation;

public sealed class UiDispatcher(Dispatcher dispatcher) : IUiDispatcher
{
    public void Post(Action action)
    {
        if (dispatcher.CheckAccess()) action(); else dispatcher.BeginInvoke(action);
    }
}
public sealed class ConfirmationService : IConfirmationService
{
    public bool Confirm(string message) => MessageBox.Show(System.Windows.Application.Current.MainWindow,
        message, "Confirm deletion", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
}

public sealed class ClipboardService : IClipboardService
{
    public void SetText(string text)
    {
        try { Clipboard.SetDataObject(text, false); }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }

    public string? GetText()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch (System.Runtime.InteropServices.ExternalException) { return null; }
    }

    public void Clear()
    {
        try { Clipboard.Clear(); }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }
}
