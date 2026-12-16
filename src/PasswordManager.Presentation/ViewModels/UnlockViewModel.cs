using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PasswordManager.Application.Abstractions;

namespace PasswordManager.Presentation.ViewModels;

public sealed partial class UnlockViewModel(ISessionService session, IMasterPasswordService master, OperationRunner runner) : ObservableObject
{
    public SecretBuffer Password { get; } = new();
    public SecretBuffer Confirmation { get; } = new();
    [ObservableProperty] private string message = "";
    public bool IsSetup => session.State == VaultState.NeedsSetup;
    public bool CanSubmit => !runner.IsBusy && (session.State is VaultState.NeedsSetup or VaultState.Locked ||
        session.State == VaultState.LockedOut && session.LockoutRemaining <= TimeSpan.Zero);
    public string Title => IsSetup ? "Create your master password" : "Unlock your vault";
    public string ActionLabel => IsSetup ? "Create vault" : "Unlock";
    public string Guidance => IsSetup ? "Use 12–128 characters. This password protects every credential in your vault." : "Enter your master password to access your credentials.";
    public string Countdown => session.LockoutRemaining > TimeSpan.Zero
        ? $"Too many attempts. Try again in {Math.Ceiling(session.LockoutRemaining.TotalSeconds)} seconds." : "";

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsSetup)); OnPropertyChanged(nameof(Title)); OnPropertyChanged(nameof(ActionLabel));
        OnPropertyChanged(nameof(Guidance)); OnPropertyChanged(nameof(Countdown)); OnPropertyChanged(nameof(CanSubmit));
        SubmitCommand.NotifyCanExecuteChanged();
    }
    public void Clear() { Password.Clear(); Confirmation.Clear(); Message = ""; Refresh(); }

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        var password = Password.Take(); var confirmation = Confirmation.Take();
        var setup = IsSetup;
        string? error = null;
        try
        {
            await runner.RunAsync(() =>
            {
                if (setup) { var result = master.Setup(password, confirmation); error = result.Success ? null : result.Error; }
                else { var result = session.Unlock(password); error = result.Success ? null : result.Error; }
            }, () => Message = error ?? "", _ => Message = "Could not open the vault. Check the database connection and try again.");
        }
        finally { SecretBuffer.Wipe(password); SecretBuffer.Wipe(confirmation); Refresh(); }
    }
}
