namespace Supermarket.Tests;

public sealed class TestRunnerSmokeTests
{
    [Xunit.Fact]
    public void XunitFactIsDiscoveredAndExecuted()
    {
        Xunit.Assert.Equal(4, 2 + 2);
    }
}
