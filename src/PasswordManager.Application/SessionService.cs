using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using PasswordManager.Application.Abstractions;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Configuration;
using PasswordManager.Domain.Encryption;
using PasswordManager.Domain.Persistence;
using PasswordManager.Domain.Time;
using PasswordManager.Encryption.Abstractions;
namespace PasswordManager.Application;
public sealed class SessionService : ISessionService, IDisposable
{
    private readonly IVaultConfigRepository repository;
    private readonly IUnitOfWork unitOfWork;
    private readonly IKeyDerivationService kdf;
    private readonly IFieldCipher cipher;
    private readonly IMasterKeyHolder holder;
    private readonly IDatabaseConnector connector;
    private readonly IClock clock;
    private readonly VaultOptions options;
    private readonly IdleTimeoutMonitor idleMonitor;
    private DateTimeOffset? lockoutUntil;
    public TimeSpan LockoutRemaining => lockoutUntil is { } until && until > clock.UtcNow
        ? until - clock.UtcNow : TimeSpan.Zero;
    public SessionService(IVaultConfigRepository repository, IUnitOfWork unitOfWork,
        IKeyDerivationService kdf, IFieldCipher cipher, IMasterKeyHolder holder,
        IDatabaseConnector connector, IClock clock, IOptions<VaultOptions> options)
    {
        this.repository = repository; this.unitOfWork = unitOfWork; this.kdf = kdf;
        this.cipher = cipher; this.holder = holder; this.connector = connector;
        this.clock = clock; this.options = options.Value;
        idleMonitor = new IdleTimeoutMonitor(clock, this.options.IdleTimeout, Lock);
        connector.ConnectionChanged += ConnectionChanged;
        if (connector.Health == ConnectionHealth.Connected) RefreshConnection();
    }
    public VaultState State { get; private set; } = VaultState.Disconnected;
    public event EventHandler<VaultState>? StateChanged;
    public void RefreshConnection()
    {
        holder.Wipe();
        if (connector.Health != ConnectionHealth.Connected) { SetState(VaultState.Disconnected); return; }
        var config = repository.Get();
        lockoutUntil = config?.LockoutUntil;
        SetState(config is null ? VaultState.NeedsSetup :
            config.LockoutUntil > clock.UtcNow ? VaultState.LockedOut : VaultState.Locked);
    }
    public UnlockResult Unlock(ReadOnlySpan<char> masterPassword)
    {
        if (State is not (VaultState.Locked or VaultState.LockedOut)) return new(false, "The vault is not locked.");
        var config = repository.Get() ?? throw new InvalidOperationException("Vault configuration is missing.");
        lockoutUntil = config.LockoutUntil;
        if (config.LockoutUntil is { } until)
        {
            if (clock.UtcNow < until) { SetState(VaultState.LockedOut); return new(false, "The vault is locked out."); }
            config = config with { FailedAttempts = 0, LockoutUntil = null };
            Save(config);
            lockoutUntil = null;
            SetState(VaultState.Locked);
        }
        if (masterPassword.IsEmpty || masterPassword.Length > 128)
            return new(false, "Enter a master password of at most 128 characters.");
        var key = kdf.DeriveKey(masterPassword, config.Salt, config.KdfParams);
        try
        {
            bool valid;
            try
            {
                var plaintext = cipher.Decrypt(config.VerificationValue, key);
                try { valid = CryptographicOperations.FixedTimeEquals(plaintext, MasterPasswordService.VerificationPlaintext); }
                finally { CryptographicOperations.ZeroMemory(plaintext); }
            }
            catch (IntegrityException) { valid = false; }
            if (!valid)
            {
                int failures = checked(config.FailedAttempts + 1);
                var lockout = failures >= 5 ? clock.UtcNow + options.LockoutDuration : (DateTimeOffset?)null;
                Save(config with { FailedAttempts = failures, LockoutUntil = lockout });
                lockoutUntil = lockout;
                if (lockout is not null) SetState(VaultState.LockedOut);
                return new(false, "Incorrect master password.");
            }
            Save(config with { FailedAttempts = 0, LockoutUntil = null });
            holder.SetKey(key); key = null!;
            SetState(VaultState.Unlocked);
            return new(true);
        }
        finally { if (key is not null) CryptographicOperations.ZeroMemory(key); }
    }
    public void Lock()
    {
        holder.Wipe();
        if (State == VaultState.Unlocked) SetState(VaultState.Locked);
    }
    public void NotifyActivity()
    {
        if (State != VaultState.Unlocked) return;
        idleMonitor.Check();
        if (State == VaultState.Unlocked) idleMonitor.NotifyActivity();
    }
    public void CheckIdleTimeout() { if (State == VaultState.Unlocked) idleMonitor.Check(); }
    internal void AcceptSetupKey(byte[] key)
    {
        try { holder.SetKey(key); }
        catch { CryptographicOperations.ZeroMemory(key); throw; }
        SetState(VaultState.Unlocked);
    }
    private void Save(VaultConfig config)
    {
        unitOfWork.Begin();
        try { repository.Save(config); unitOfWork.Commit(); }
        catch { unitOfWork.Rollback(); throw; }
    }
    private void ConnectionChanged(object? sender, ConnectionHealthChangedEventArgs e) => RefreshConnection();
    private void SetState(VaultState state) { if (State != state) { State = state; if (state == VaultState.Unlocked) idleMonitor.NotifyActivity(); StateChanged?.Invoke(this, state); } }
    public void Dispose() { connector.ConnectionChanged -= ConnectionChanged; holder.Wipe(); }
}
