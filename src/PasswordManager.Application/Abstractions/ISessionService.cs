namespace PasswordManager.Application.Abstractions;
public enum VaultState { Disconnected, NeedsSetup, Locked, LockedOut, Unlocked }
public sealed record UnlockResult(bool Success, string? Error = null);
public interface ISessionService
{
    VaultState State { get; }
    TimeSpan LockoutRemaining => TimeSpan.Zero;
    event EventHandler<VaultState>? StateChanged;
    void RefreshConnection();
    UnlockResult Unlock(ReadOnlySpan<char> masterPassword);
    void Lock();
    void NotifyActivity();
    void CheckIdleTimeout();
}
