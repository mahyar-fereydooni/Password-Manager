using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PasswordManager.Application.Abstractions;

namespace PasswordManager.Presentation.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ISessionService session;
    private readonly IUiDispatcher dispatcher;
    private readonly Func<Task> reconnect;
    private bool refreshPending;
    public OperationRunner Runner { get; }
    public UnlockViewModel Unlock { get; }
    public VaultViewModel Vault { get; }
    public ChangeMasterPasswordViewModel ChangePassword { get; }
    [ObservableProperty] private VaultState state;
    [ObservableProperty] private string connectionMessage = "The database is unavailable. Check the connection settings and retry.";
    public bool IsUnlocked => State == VaultState.Unlocked;
    public bool IsDisconnected => State == VaultState.Disconnected;
    public bool IsLocked => !IsUnlocked && !IsDisconnected;
    public MainViewModel(ISessionService session, OperationRunner runner, UnlockViewModel unlock, VaultViewModel vault,
        ChangeMasterPasswordViewModel changePassword, IUiDispatcher dispatcher, Func<Task> reconnect)
    {
        this.session = session; this.dispatcher = dispatcher; this.reconnect = reconnect;
        Runner = runner; Unlock = unlock; Vault = vault; ChangePassword = changePassword; State = session.State;
        session.StateChanged += StateChanged;
        runner.PropertyChanged += BusyChanged;
    }
    private void BusyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        Unlock.Refresh();
        if (!Runner.IsBusy && IsUnlocked && refreshPending)
        { refreshPending = false; Vault.RefreshCommand.Execute(null); }
    }
    private void StateChanged(object? sender, VaultState state) => dispatcher.Post(() =>
    {
        State = state;
        if (state == VaultState.Disconnected)
            ConnectionMessage = "The database connection was lost. Your vault is locked. Check the database and retry the connection.";
        OnPropertyChanged(nameof(IsUnlocked)); OnPropertyChanged(nameof(IsDisconnected)); OnPropertyChanged(nameof(IsLocked));
        Unlock.Clear();
        if (state != VaultState.Unlocked) { Vault.Clear(); ChangePassword.Clear(); }
        else if (Runner.IsBusy) refreshPending = true;
        else Vault.RefreshCommand.Execute(null);
    });
    public async Task TickAsync()
    {
        Unlock.Refresh();
        if (!Runner.IsBusy) session.CheckIdleTimeout();
        await Task.CompletedTask;
    }
    [RelayCommand] private void Lock() { if (!Runner.IsBusy) session.Lock(); }
    [RelayCommand] private void ShowChangePassword()
    {
        if (IsUnlocked && !Runner.IsBusy && !ChangePassword.IsOpen) { Vault.Editor.Clear(); ChangePassword.Clear(); ChangePassword.IsOpen = true; }
    }
    [RelayCommand]
    private async Task ReconnectAsync()
    {
        if (Runner.IsBusy) return;
        ConnectionMessage = "Connecting to the vault database…";
        await Runner.RunAsync(() => reconnect().GetAwaiter().GetResult(),
            () => ConnectionMessage = "", _ => ConnectionMessage = "Could not connect. Check the database and connection settings, then retry.");
    }
    public void Dispose() { session.StateChanged -= StateChanged; Runner.PropertyChanged -= BusyChanged; Unlock.Clear(); Vault.Clear(); ChangePassword.Clear(); }
}
