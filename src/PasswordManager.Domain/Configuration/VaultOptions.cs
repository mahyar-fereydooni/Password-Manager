namespace PasswordManager.Domain.Configuration;

public sealed class VaultOptions
{
    public const string SectionName = "Vault";

    public string ConnectionString { get; set; } = string.Empty;

    public int IdleTimeoutSeconds { get; set; } = 300;

    public int LockoutDurationSeconds { get; set; } = 30;

    public int ConnectBudgetSeconds { get; set; } = 10;

    public int ConnectRetryCount { get; set; } = 3;

    public int ConnectRetryIntervalSeconds { get; set; } = 5;

    public TimeSpan IdleTimeout => TimeSpan.FromSeconds(IdleTimeoutSeconds);

    public TimeSpan LockoutDuration => TimeSpan.FromSeconds(LockoutDurationSeconds);

    public TimeSpan ConnectBudget => TimeSpan.FromSeconds(ConnectBudgetSeconds);

    public TimeSpan ConnectRetryInterval => TimeSpan.FromSeconds(ConnectRetryIntervalSeconds);
}
