using Mindweave.Application.Quotes;
using Mindweave.Infrastructure.Platform;

namespace Mindweave.Infrastructure.Tests.Platform;

/// <summary>Starting at login as macOS reports it (requirements §10.11.1, architecture §18.3).</summary>
public sealed class LoginItemTests
{
    [Theory]
    [InlineData(0, LoginItemState.Off)]
    [InlineData(1, LoginItemState.On)]
    [InlineData(2, LoginItemState.NeedsApproval)]
    [InlineData(3, LoginItemState.Off)]
    [InlineData(-1, LoginItemState.NotAvailable)]
    public void Each_status_the_system_reports_has_its_state(int status, LoginItemState state) =>
        Assert.Equal(state, MacLoginItem.StateOf(status));

    [Fact]
    public void An_application_never_registered_can_be_turned_on()
    {
        // macOS answers SMAppServiceStatusNotFound, not NotRegistered, for an application bundle that was never a login
        // item (seen on macOS 27 with the daily build, 2026-12-05); the switch was greyed out.
        Assert.Equal(LoginItemState.Off, MacLoginItem.StateOf(MacNative.LoginItemNotFound));
    }

    [Fact]
    public void A_test_run_is_not_an_application_bundle()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "macOS only");
        Assert.Equal(LoginItemState.NotAvailable, LoginItems.ForPlatform(Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance).State);
    }
}
