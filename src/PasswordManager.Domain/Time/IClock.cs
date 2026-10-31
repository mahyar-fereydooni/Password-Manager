namespace PasswordManager.Domain.Time;

/// <summary>
/// Abstraction over the current time so that timeouts, lockout, idle auto-lock,
/// and connection retry are deterministically testable. The default
/// implementation is <see cref="SystemClock"/>; tests substitute a fake clock.
/// </summary>
public interface IClock
{
    /// <summary>The current instant in UTC.</summary>
    DateTimeOffset UtcNow { get; }

    /// <summary>
    /// Waits for the given duration before completing. Routing waits through the
    /// clock (rather than calling <see cref="System.Threading.Tasks.Task.Delay(TimeSpan)"/>
    /// directly) keeps time-dependent policies such as the connection retry
    /// interval deterministically testable: a fake clock can satisfy the wait
    /// instantly while still advancing virtual time, so tests incur no real
    /// delay. The production <see cref="SystemClock"/> waits for real wall-clock
    /// time.
    /// </summary>
    /// <param name="duration">How long to wait. Non-positive durations complete immediately.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken = default);
}
