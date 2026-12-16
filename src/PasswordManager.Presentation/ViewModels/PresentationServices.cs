using System.Security.Cryptography;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PasswordManager.Presentation.ViewModels;

public interface IUiDispatcher { void Post(Action action); }
public interface IConfirmationService { bool Confirm(string message); }

public interface IClipboardService
{
    void SetText(string text);
    string? GetText();
    void Clear();
}

public sealed class NullClipboardService : IClipboardService
{
    private string? last;
    public void SetText(string text) => last = text;
    public string? GetText() => last;
    public void Clear() => last = null;
}

public sealed class SecretBuffer
{
    private char[] value = [];
    public event EventHandler? Changed;
    public int Length => value.Length;
    public void Replace(char[] input) { Clear(); value = input; Changed?.Invoke(this, EventArgs.Empty); }
    public char[] CopyChars() => value.ToArray();
    public char[] Take() { var result = value; value = []; Changed?.Invoke(this, EventArgs.Empty); return result; }
    public void Clear() { Wipe(value); value = []; Changed?.Invoke(this, EventArgs.Empty); }
    public static void Wipe(char[] input) => CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(input.AsSpan()));
}

// The shared DbContext cannot run concurrent operations.
public sealed partial class OperationRunner : ObservableObject
{
    [ObservableProperty] private bool isBusy;
    public async Task RunAsync(Action action, Action? completed = null, Action<Exception>? failed = null)
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await Task.Run(action); completed?.Invoke(); }
        catch (Exception ex) { failed?.Invoke(ex); }
        finally { IsBusy = false; }
    }
}
