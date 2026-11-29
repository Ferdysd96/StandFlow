using System.Globalization;
using StandFlow.Application.Localization;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Timer;

namespace StandFlow.Tests.Application;

public class LocalizedMessagesTests
{
    private static TimeSpan M(double m) => TimeSpan.FromMinutes(m);

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("pt-BR")]
    public void Notification_titles_differ_from_spanish_in_every_translated_language(string code)
    {
        var d = new RoutineDurations(M(60), M(30), M(5), true);
        var spanish = NotificationComposer.TransitionTitle(ActivityType.Standing, d);

        using var _ = TestCulture.Use(code, LocalizationService.FormatCulture(code, CultureInfo.InvariantCulture).Name);

        var translated = NotificationComposer.TransitionTitle(ActivityType.Standing, d);
        Assert.NotEqual(spanish, translated);
        Assert.False(string.IsNullOrWhiteSpace(translated));
    }
}
