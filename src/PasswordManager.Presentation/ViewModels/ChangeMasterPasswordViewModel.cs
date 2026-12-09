using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PasswordManager.Application.Abstractions;

namespace PasswordManager.Presentation.ViewModels;

public sealed partial class ChangeMasterPasswordViewModel(ISessionService session, IMasterPasswordService master, OperationRunner runner) : ObservableObject
{
    public SecretBuffer Current { get; } = new();
    public SecretBuffer NewPassword { get; } = new();
    public SecretBuffer Confirmation { get; } = new();
    [ObservableProperty] private bool isOpen;
    [ObservableProperty] private string message = "";
    [ObservableProperty] private bool isChanging;
    public void Clear() { Current.Clear(); NewPassword.Clear(); Confirmation.Clear(); Message = ""; IsOpen = false; }
    [RelayCommand] private void Cancel() { if (!runner.IsBusy) Clear(); }
    [RelayCommand]
    private async Task ChangeAsync()
    {
        if (runner.IsBusy || session.State != VaultState.Unlocked) return;
        var current = Current.Take(); var next = NewPassword.Take(); var confirmation = Confirmation.Take();
        IsChanging = true; Message = "Re-encrypting your vault…";
        ChangeResult? result = null;
        try
        {
            await runner.RunAsync(() => result = master.Change(current, next, confirmation),
                () => { if (session.State == VaultState.Unlocked) Message = result!.Success ? "Master password changed." : result.Error ?? "Password change failed."; },
                _ => { if (session.State == VaultState.Unlocked) Message = "Password change failed. Try again after checking your connection."; });
        }
        finally { SecretBuffer.Wipe(current); SecretBuffer.Wipe(next); SecretBuffer.Wipe(confirmation); IsChanging = false; }
    }
}
