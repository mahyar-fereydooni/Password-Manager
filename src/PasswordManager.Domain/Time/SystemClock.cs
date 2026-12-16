namespace PasswordManager.Domain.Time;

/// <summary>
/// Default <see cref="IClock"/> backed by the operating-system clock.
/// Registered as the default clock in production; replaced by a fake in tests.
/// </summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    /// <inheritdoc />
    public Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken = default) =>
        duration <= TimeSpan.Zero
            ? Task.CompletedTask
            : Task.Delay(duration, cancellationToken);
}
