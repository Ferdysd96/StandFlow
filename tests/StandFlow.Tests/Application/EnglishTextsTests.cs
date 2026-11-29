using System.Text;
using StandFlow.Application.Export;
using StandFlow.Application.Profiles;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Timer;
using StandFlow.Infrastructure.Persistence;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Application;

public class EnglishTextsTests
{
    private static TimeSpan M(double m) => TimeSpan.FromMinutes(m);

    [Fact]
    public void Notification_titles_use_english_when_the_ui_culture_is_not_translated()
    {
        using var _ = TestCulture.Use("ja", "ja-JP");
        var d = new RoutineDurations(M(60), M(30), M(5), true);

        Assert.Equal("Time to stand up", NotificationComposer.TransitionTitle(ActivityType.Standing, d));
        Assert.Equal("Sitting", NotificationComposer.ActivityName(ActivityType.Sitting));
    }

    [Fact]
    public void Seeded_profile_names_are_translated_by_id_only_while_unchanged()
    {
        using var _ = TestCulture.Use("en", "en-US");

        Assert.Equal("Beginner", ProfileNames.Display(new RoutineProfile { Id = BuiltInProfileIds.Beginner, Name = "Principiante" }));
        Assert.Equal("Mi rutina", ProfileNames.Display(new RoutineProfile { Id = BuiltInProfileIds.Custom, Name = "Mi rutina" }));
        Assert.Equal("Moderado", ProfileNames.Display(new RoutineProfile { Id = Guid.NewGuid(), Name = "Moderado" }));
    }

    [Fact]
    public async Task Duplicating_a_builtin_profile_names_the_copy_in_english()
    {
        await using var db = await ProfileHarness.CreateAsync();
        using var _ = TestCulture.Use("en", "en-US");

        var first = await db.Profiles.DuplicateAsync(Seed.ModerateId);
        var second = await db.Profiles.DuplicateAsync(Seed.ModerateId);

        Assert.Equal("Moderate (copy)", first.Name);
        Assert.Equal("Moderate (copy 2)", second.Name);
    }

    [Fact]
    public async Task Csv_is_written_in_english()
    {
        using var _ = TestCulture.Use("en", "en-US");
        var start = new DateTimeOffset(2026, 11, 30, 13, 0, 0, TimeSpan.Zero);
        var seg = new SegmentRecord(Guid.Parse("11111111-1111-1111-1111-111111111111"), ActivityType.Sitting, start,
            start.AddMinutes(60), 3600, 2730, 870, SegmentStatus.Completed, EndReason.PlannedTransition, false, []);
        using var ms = new MemoryStream();

        await CsvExporter.WriteAsync(ms, [seg], TestZones.Minus3);

        var lines = new UTF8Encoding(false).GetString(ms.ToArray(), 3, ms.ToArray().Length - 3).Split("\r\n");
        Assert.Equal("Id,Date,Activity,Start,End,PlannedMin,ActualMin,PausedMin,Status,Reason,Edited", lines[0]);
        Assert.Equal(
            "11111111-1111-1111-1111-111111111111,2026-11-30,Sitting,2026-11-30T10:00:00,2026-11-30T11:00:00,60.0,45.5,14.5,Completed,Planned transition,No",
            lines[1]);
    }
}

internal sealed class ProfileHarness : IAsyncDisposable
{
    private readonly TestDb _db;
    private readonly SessionService _session;

    public ProfileService Profiles { get; }

    private ProfileHarness(TestDb db)
    {
        _db = db;
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero), TestZones.Minus3);
        _session = new SessionService(clock, db.Settings, db.Profiles, db.Activity, db.Snapshots,
            new FakeScheduler(clock), new FakeNotificationService(), new FakeSoundPlayer(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionService>.Instance);
        Profiles = new ProfileService(db.Profiles, db.Settings, _session, new StandFlow.Application.Settings.SettingsGate());
    }

    public static async Task<ProfileHarness> CreateAsync() => new(await TestDb.CreateAsync());

    public async ValueTask DisposeAsync()
    {
        await _session.DisposeAsync();
        _db.Dispose();
    }
}
