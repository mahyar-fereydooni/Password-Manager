namespace PasswordManager.Domain.Time;

public interface IClock
{
    DateTimeOffset UtcNow { get; }

    Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken = default);
}
