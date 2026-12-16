namespace PasswordManager.Domain.Configuration;

/// <summary>
/// Strongly-typed, bindable settings for the vault. Populated from
/// <c>appsettings.json</c> under the <see cref="SectionName"/> section.
/// Every timing value is expressed in seconds and surfaced as a
/// <see cref="TimeSpan"/> helper so services stay unit-agnostic.
/// </summary>
public sealed class VaultOptions
{
    /// <summary>Configuration section these options bind from.</summary>
    public const string SectionName = "Vault";

    /// <summary>
    /// PostgreSQL connection string used by the data-access layer.
    /// </summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Idle time, in seconds, after which the vault auto-locks. Default 300s.
    /// </summary>
    public int IdleTimeoutSeconds { get; set; } = 300;

    /// <summary>
    /// Duration, in seconds, the vault stays locked out after too many
    /// consecutive failed unlock attempts. Default 30s.
    /// </summary>
    public int LockoutDurationSeconds { get; set; } = 30;

    /// <summary>
    /// Total budget, in seconds, for an initial connection attempt. Default 10s.
    /// </summary>
    public int ConnectBudgetSeconds { get; set; } = 10;

    /// <summary>
    /// Number of retries after the initial connection attempt fails. Default 3.
    /// </summary>
    public int ConnectRetryCount { get; set; } = 3;

    /// <summary>
    /// Fixed interval, in seconds, between connection retries. Default 5s.
    /// </summary>
    public int ConnectRetryIntervalSeconds { get; set; } = 5;

    public TimeSpan IdleTimeout => TimeSpan.FromSeconds(IdleTimeoutSeconds);

    public TimeSpan LockoutDuration => TimeSpan.FromSeconds(LockoutDurationSeconds);

    public TimeSpan ConnectBudget => TimeSpan.FromSeconds(ConnectBudgetSeconds);

    public TimeSpan ConnectRetryInterval => TimeSpan.FromSeconds(ConnectRetryIntervalSeconds);
}
