using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using PasswordManager.Presentation.ViewModels;

namespace PasswordManager.Presentation.Controls;

/// <summary>View-only adapter: PasswordBox never binds a master password as an immutable string.</summary>
public static class PasswordInput
{
    public static readonly DependencyProperty BufferProperty = DependencyProperty.RegisterAttached(
        "Buffer", typeof(SecretBuffer), typeof(PasswordInput), new PropertyMetadata(null, BufferChanged));
    private static readonly DependencyProperty UpdatingProperty = DependencyProperty.RegisterAttached(
        "Updating", typeof(bool), typeof(PasswordInput), new PropertyMetadata(false));
    private static readonly DependencyProperty HandlerProperty = DependencyProperty.RegisterAttached(
        "Handler", typeof(EventHandler), typeof(PasswordInput));
    public static SecretBuffer? GetBuffer(DependencyObject obj) => (SecretBuffer?)obj.GetValue(BufferProperty);
    public static void SetBuffer(DependencyObject obj, SecretBuffer value) => obj.SetValue(BufferProperty, value);

    private static void BufferChanged(DependencyObject obj, DependencyPropertyChangedEventArgs e)
    {
        if (obj is PasswordBox box)
        {
            AttachPasswordBox(box, e.OldValue as SecretBuffer, e.NewValue as SecretBuffer);
        }
        else if (obj is TextBox textBox)
        {
            AttachTextBox(textBox, e.OldValue as SecretBuffer, e.NewValue as SecretBuffer);
        }
    }

    private static void AttachPasswordBox(PasswordBox box, SecretBuffer? oldBuffer, SecretBuffer? newBuffer)
    {
        if (oldBuffer is not null && box.GetValue(HandlerProperty) is EventHandler previous) oldBuffer.Changed -= previous;
        box.PasswordChanged -= PasswordChanged;
        box.Unloaded -= PasswordBoxUnloaded;
        box.Loaded -= Loaded;
        if (newBuffer is null) return;
        EventHandler handler = (_, _) =>
        {
            if ((bool)box.GetValue(UpdatingProperty)) return;
            box.Dispatcher.Invoke(() => SyncPasswordBox(box, newBuffer));
        };
        box.SetValue(HandlerProperty, handler); newBuffer.Changed += handler;
        box.PasswordChanged += PasswordChanged; box.Unloaded += PasswordBoxUnloaded; box.Loaded += Loaded;
        SyncPasswordBox(box, newBuffer);
    }

    private static void AttachTextBox(TextBox textBox, SecretBuffer? oldBuffer, SecretBuffer? newBuffer)
    {
        if (oldBuffer is not null && textBox.GetValue(HandlerProperty) is EventHandler previous) oldBuffer.Changed -= previous;
        textBox.TextChanged -= TextBoxChanged;
        textBox.Unloaded -= TextBoxUnloaded;
        textBox.Loaded -= Loaded;
        if (newBuffer is null) return;
        EventHandler handler = (_, _) =>
        {
            if ((bool)textBox.GetValue(UpdatingProperty)) return;
            textBox.Dispatcher.Invoke(() => SyncTextBox(textBox, newBuffer));
        };
        textBox.SetValue(HandlerProperty, handler); newBuffer.Changed += handler;
        textBox.TextChanged += TextBoxChanged; textBox.Unloaded += TextBoxUnloaded; textBox.Loaded += Loaded;
        SyncTextBox(textBox, newBuffer);
    }

    private static void SyncPasswordBox(PasswordBox box, SecretBuffer buffer)
    {
        box.SetValue(UpdatingProperty, true);
        try
        {
            if (buffer.Length == 0)
            {
                box.Clear();
            }
            else
            {
                var chars = buffer.CopyChars();
                try { box.Password = new string(chars); }
                finally { SecretBuffer.Wipe(chars); }
            }
        }
        finally { box.SetValue(UpdatingProperty, false); }
    }

    private static void SyncTextBox(TextBox textBox, SecretBuffer buffer)
    {
        textBox.SetValue(UpdatingProperty, true);
        try
        {
            if (buffer.Length == 0)
            {
                textBox.Clear();
            }
            else
            {
                var chars = buffer.CopyChars();
                try { textBox.Text = new string(chars); }
                finally { SecretBuffer.Wipe(chars); }
            }
        }
        finally { textBox.SetValue(UpdatingProperty, false); }
    }

    private static void Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is DependencyObject obj && GetBuffer(obj) is { } buffer && obj.GetValue(HandlerProperty) is EventHandler handler)
        {
            buffer.Changed -= handler;
            buffer.Changed += handler;
        }
    }

    private static void PasswordBoxUnloaded(object sender, RoutedEventArgs e)
    {
        var box = (PasswordBox)sender;
        if (GetBuffer(box) is { } buffer && box.GetValue(HandlerProperty) is EventHandler handler)
        { buffer.Clear(); buffer.Changed -= handler; }
        box.Clear();
    }

    private static void TextBoxUnloaded(object sender, RoutedEventArgs e)
    {
        var textBox = (TextBox)sender;
        if (GetBuffer(textBox) is { } buffer && textBox.GetValue(HandlerProperty) is EventHandler handler)
        { buffer.Clear(); buffer.Changed -= handler; }
        textBox.Clear();
    }

    private static void PasswordChanged(object sender, RoutedEventArgs e)
    {
        var box = (PasswordBox)sender;
        if ((bool)box.GetValue(UpdatingProperty) || GetBuffer(box) is not { } buffer) return;
        using var secure = box.SecurePassword;
        var pointer = Marshal.SecureStringToGlobalAllocUnicode(secure);
        var chars = new char[secure.Length];
        box.SetValue(UpdatingProperty, true);
        try { Marshal.Copy(pointer, chars, 0, chars.Length); buffer.Replace(chars); }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(pointer); box.SetValue(UpdatingProperty, false); }
    }

    private static void TextBoxChanged(object sender, TextChangedEventArgs e)
    {
        var textBox = (TextBox)sender;
        if ((bool)textBox.GetValue(UpdatingProperty) || GetBuffer(textBox) is not { } buffer) return;
        textBox.SetValue(UpdatingProperty, true);
        try { buffer.Replace(textBox.Text.ToCharArray()); }
        finally { textBox.SetValue(UpdatingProperty, false); }
    }
}
