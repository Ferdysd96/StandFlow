using StandFlow.Application.Abstractions;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Timer;

namespace StandFlow.Tests.Application;

public class NotificationComposerTests
{
    private static readonly Guid Seg = Guid.NewGuid();
    private static readonly RoutineDurations Durations = RoutineDurations.Moderate;

    private static NotificationRequest Compose(NotificationKind kind, ActivityType current, ActivityType next,
        UserSettings? s = null, RoutineDurations? d = null, double elapsedMin = 60) =>
        NotificationComposer.Compose(new NotificationDue(kind, Seg, current, next), s ?? new UserSettings(),
            d ?? Durations, TimeSpan.FromMinutes(elapsedMin))!;

    [Fact]
    public void Composer_texts()
    {
        var s = new UserSettings { SnoozeMinutes = 10 };
        var r = Compose(NotificationKind.TransitionDue, ActivityType.Standing, ActivityType.Movement, s,
            Durations with { Movement = TimeSpan.FromMinutes(5) });

        Assert.Equal("Camina o estírate durante 5 minutos", r.Title);
        Assert.Equal("Buen momento para moverte.", r.Body);
        Assert.Equal(["Ya cambié", "Posponer 10 min", "+5 min"], r.Buttons.Select(b => b.Label));
        Assert.Equal(NotificationCategory.Transition, r.Category);
        Assert.Equal($"seg-{Seg}", r.Tag);
        Assert.Equal(Seg, r.SegmentId);
        Assert.Equal(SoundCue.Transition, r.Sound);
    }

    [Fact]
    public void Transition_title_matches_toast_title()
    {
        var d = Durations with { Movement = TimeSpan.FromMinutes(7) };
        (ActivityType Current, ActivityType Next)[] pairs =
        [
            (ActivityType.Sitting, ActivityType.Standing),
            (ActivityType.Standing, ActivityType.Movement),
            (ActivityType.Movement, ActivityType.Sitting),
        ];
        foreach (var (current, next) in pairs)
        {
            Assert.Equal(Compose(NotificationKind.TransitionDue, current, next, d: d).Title,
                NotificationComposer.TransitionTitle(next, d));
        }

        Assert.Equal("Camina o estírate durante 7 minutos", NotificationComposer.TransitionTitle(ActivityType.Movement, d));
    }

    [Fact]
    public void Auto_mode_transition_offers_only_extend()
    {
        var s = new UserSettings { TransitionMode = TransitionMode.Auto };
        var r = Compose(NotificationKind.TransitionDue, ActivityType.Sitting, ActivityType.Standing, s);

        Assert.Equal("Es momento de trabajar de pie", r.Title);
        var button = Assert.Single(r.Buttons);
        Assert.Equal(("+5 min", NotificationAction.Extend5), (button.Label, button.Action));
    }

    [Fact]
    public void Transition_to_standing_and_sitting()
    {
        var standing = Compose(NotificationKind.TransitionDue, ActivityType.Sitting, ActivityType.Standing, elapsedMin: 62.4);
        Assert.Equal("Es momento de trabajar de pie", standing.Title);
        Assert.Equal("Llevas 62 min sentado.", standing.Body);

        var sitting = Compose(NotificationKind.TransitionDue, ActivityType.Movement, ActivityType.Sitting);
        Assert.Equal("Es momento de sentarte", sitting.Title);
        Assert.Equal("Movimiento completado.", sitting.Body);

        var fromStanding = Compose(NotificationKind.TransitionDue, ActivityType.Standing, ActivityType.Sitting);
        Assert.Equal("De pie completado.", fromStanding.Body);
    }

    [Fact]
    public void Reminder_keeps_title_with_reminder_body()
    {
        var r = Compose(NotificationKind.TransitionReminder, ActivityType.Sitting, ActivityType.Standing);
        Assert.Equal("Es momento de trabajar de pie", r.Title);
        Assert.Equal("Recordatorio", r.Body);
        Assert.Equal(3, r.Buttons.Count);
        Assert.Equal(NotificationCategory.Transition, r.Category);
        Assert.Equal(SoundCue.Reminder, r.Sound);
    }

    [Fact]
    public void Early_reminder_has_no_body_nor_buttons()
    {
        var r = Compose(NotificationKind.EarlyReminder, ActivityType.Sitting, ActivityType.Standing,
            new UserSettings { EarlyReminderMinutes = 2 });
        Assert.Equal("En 2 min te toca: De pie", r.Title);
        Assert.Equal("", r.Body);
        Assert.Empty(r.Buttons);
        Assert.Equal(NotificationCategory.EarlyReminder, r.Category);
        Assert.Equal($"seg-{Seg}", r.Tag);
    }

    [Fact]
    public void Goal_and_prompts()
    {
        var goal = NotificationComposer.Goal(120);
        Assert.Equal("¡Has alcanzado tu objetivo diario!", goal.Title);
        Assert.Equal("120 min de pie hoy.", goal.Body);
        Assert.Empty(goal.Buttons);
        Assert.Equal(SoundCue.Goal, goal.Sound);
        Assert.Null(goal.SegmentId);

        var start = NotificationComposer.StartPrompt(new TimeOnly(9, 0));
        Assert.Equal("¿Comenzar jornada?", start.Title);
        Assert.Equal("Tu horario empieza a las 09:00.", start.Body);
        Assert.Equal([("Comenzar", NotificationAction.StartDay)], start.Buttons.Select(b => (b.Label, b.Action)));
        Assert.Equal(NotificationComposer.StartPromptTag, start.Tag);

        var end = NotificationComposer.EndPrompt(new TimeOnly(18, 30));
        Assert.Equal("¿Finalizar jornada?", end.Title);
        Assert.Equal("Tu horario terminó a las 18:30.", end.Body);
        Assert.Equal([("Finalizar", NotificationAction.EndDay), ("Seguir trabajando", NotificationAction.KeepWorking)],
            end.Buttons.Select(b => (b.Label, b.Action)));
        Assert.Equal(NotificationComposer.EndPromptTag, end.Tag);
    }
}
