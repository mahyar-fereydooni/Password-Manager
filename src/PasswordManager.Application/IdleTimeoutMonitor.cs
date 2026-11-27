using PasswordManager.Domain.Time;

namespace PasswordManager.Application;

/// <summary>Checks elapsed idle time using the same clock as activity recording.</summary>
public sealed class IdleTimeoutMonitor(IClock clock, TimeSpan timeout, Action lockVault)
{
    private DateTimeOffset lastActivity = clock.UtcNow;

    public void NotifyActivity() => lastActivity = clock.UtcNow;

    public void Check()
    {
        if (clock.UtcNow - lastActivity >= timeout)
            lockVault();
    }
}
