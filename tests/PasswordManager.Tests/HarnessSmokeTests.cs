using FsCheck.Xunit;

namespace PasswordManager.Tests;

/// <summary>
/// Placeholder tests that confirm the test harness runs: one xUnit example
/// test and one FsCheck property test. Milestone 1 onward replaces/adds the
/// real correctness properties.
/// </summary>
public class HarnessSmokeTests
{
    [Fact]
    public void Xunit_harness_runs()
    {
        Assert.True(true);
    }

    [Property]
    public bool FsCheck_harness_runs(int x)
    {
        // Trivial always-true property to prove the FsCheck/xUnit integration
        // generates cases and reports through the runner. Adding 0 is the
        // identity, so this holds for every generated int.
        return x + 0 == x;
    }
}
