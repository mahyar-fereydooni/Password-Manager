using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PasswordManager.Application.Abstractions;

namespace PasswordManager.Presentation.ViewModels;

public sealed partial class CredentialEditViewModel : ObservableObject
{
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%^&*-_=+?";
    private const string AllChars = Lower + Upper + Digits + Symbols;

    public Guid? Id { get; private set; }
    [ObservableProperty] private string serviceName = "";
    [ObservableProperty] private string username = "";
    [ObservableProperty] private string serviceAddress = "";
    [ObservableProperty] private string serviceNameError = "";
    [ObservableProperty] private string usernameError = "";
    [ObservableProperty] private string passwordError = "";
    [ObservableProperty] private string serviceAddressError = "";
    [ObservableProperty] private bool isOpen;
    [ObservableProperty] private bool isPasswordVisible;
    public SecretBuffer Password { get; } = new();
    public bool IsEditing => Id is not null;
    public string Title => IsEditing ? "Edit credential" : "Add credential";
    public void Open(CredentialView? credential = null)
    {
        Clear(); Id = credential?.Id; ServiceName = credential?.ServiceName ?? "";
        Username = credential?.Username ?? ""; ServiceAddress = credential?.ServiceAddress ?? "";
        Password.Replace(credential?.Password.ToCharArray() ?? []);
        IsOpen = true; OnPropertyChanged(nameof(IsEditing)); OnPropertyChanged(nameof(Title));
    }

    [RelayCommand]
    private void GeneratePassword()
    {
        const int length = 20;
        var chars = new char[length];
        chars[0] = Lower[RandomNumberGenerator.GetInt32(Lower.Length)];
        chars[1] = Upper[RandomNumberGenerator.GetInt32(Upper.Length)];
        chars[2] = Digits[RandomNumberGenerator.GetInt32(Digits.Length)];
        chars[3] = Symbols[RandomNumberGenerator.GetInt32(Symbols.Length)];
        for (var i = 4; i < length; i++)
            chars[i] = AllChars[RandomNumberGenerator.GetInt32(AllChars.Length)];
        RandomNumberGenerator.Shuffle(chars.AsSpan());
        Password.Replace(chars);
        PasswordError = "";
    }

    [RelayCommand]
    private void TogglePasswordVisibility() => IsPasswordVisible = !IsPasswordVisible;
    public CredentialInput? TakeValidatedInput()
    {
        var password = Password.Take();
        try
        {
            ServiceNameError = Required(ServiceName, "Service name", 100);
            UsernameError = Required(Username, "Username", 255);
            PasswordError = password.AsSpan().IsWhiteSpace() || password.Length is < 1 or > 255
                ? "Enter a password of 1–255 characters, not only spaces." : "";
            ServiceAddressError = ServiceAddress.Length > 2048 ? "Use at most 2048 characters." : "";
            if (new[] { ServiceNameError, UsernameError, PasswordError, ServiceAddressError }.Any(x => x.Length > 0))
            { Password.Replace(password.ToArray()); return null; }
            return new(ServiceName, Username, new string(password), ServiceAddress);
        }
        finally { SecretBuffer.Wipe(password); }
    }
    private static string Required(string value, string name, int max) => string.IsNullOrWhiteSpace(value) || value.Length > max
        ? $"{name} must contain 1–{max} characters, not only spaces." : "";
    public void Clear()
    {
        Id = null; ServiceName = Username = ServiceAddress = ""; Password.Clear(); IsOpen = false; IsPasswordVisible = false;
        ServiceNameError = UsernameError = PasswordError = ServiceAddressError = "";
        OnPropertyChanged(nameof(IsEditing)); OnPropertyChanged(nameof(Title));
    }
}
