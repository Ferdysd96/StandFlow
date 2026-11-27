using StandFlow.Application.Abstractions;
using StandFlow.Infrastructure.Platform;

namespace StandFlow.Tests.Infrastructure;

public class ToastArgsTests
{
    [Fact]
    public void roundtrip_with_segment()
    {
        var id = Guid.NewGuid();
        var parsed = ToastArgs.Parse(ToastArgs.Format(NotificationAction.Snooze, id));
        Assert.Equal(new NotificationActivation(NotificationAction.Snooze, id), parsed);
    }

    [Fact]
    public void roundtrip_without_segment()
        => Assert.Equal(new NotificationActivation(NotificationAction.StartDay, null),
            ToastArgs.Parse(ToastArgs.Format(NotificationAction.StartDay, null)));

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("action=Nope&segment=")]
    public void empty_or_unknown_defaults_to_open(string raw)
        => Assert.Equal(new NotificationActivation(NotificationAction.Open, null), ToastArgs.Parse(raw));
}
