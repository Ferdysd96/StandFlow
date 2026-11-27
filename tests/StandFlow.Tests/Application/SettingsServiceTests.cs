using Microsoft.Extensions.Logging.Abstractions;
using StandFlow.Application;
using StandFlow.Application.Profiles;
using StandFlow.Application.Sessions;
using StandFlow.Application.Settings;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Application;

public class SettingsServiceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Harness : IAsyncDisposable
    {
        private Harness(TestDb db) { Db = db; }

        public TestDb Db { get; }
        public FakeAutoStartService AutoStart { get; } = new();
        public SessionService Session { get; private set; } = null!;
        public SettingsService Settings { get; private set; } = null!;
        public ProfileService Profiles { get; private set; } = null!;

        public static async Task<Harness> CreateAsync()
        {
            var db = await TestDb.CreateAsync();
            var h = new Harness(db);
            var clock = new FakeClock(T0, TestZones.Minus3);
            h.Session = new SessionService(clock, db.Settings, db.Profiles, db.Activity, db.Snapshots,
                new FakeScheduler(clock), new FakeNotificationService(), new FakeSoundPlayer(),
                NullLogger<SessionService>.Instance);
            var gate = new SettingsGate();
            h.Settings = new SettingsService(db.Settings, db.Profiles, h.AutoStart, h.Session, gate, NullLogger<SettingsService>.Instance);
            h.Profiles = new ProfileService(db.Profiles, db.Settings, h.Session, gate);
            return h;
        }

        public async ValueTask DisposeAsync()
        {
            await Session.DisposeAsync();
            Db.Dispose();
        }
    }

    [Fact]
    public async Task Save_settings_toggles_autostart()
    {
        await using var h = await Harness.CreateAsync();
        var s = await h.Settings.GetAsync();
        s.StartWithWindows = false;
        s.SoundVolume = 30;
        UserSettings? raised = null;
        h.Settings.Changed += (_, v) => raised = v;

        await h.Settings.SaveAsync(s);

        Assert.False(h.AutoStart.Enabled);
        Assert.Equal(1, h.AutoStart.SetCalls);
        Assert.Equal(30, (await h.Db.Settings.GetAsync(Ct)).SoundVolume);
        Assert.Equal(30, raised?.SoundVolume);

        s.StartWithWindows = true;
        await h.Settings.SaveAsync(s);
        Assert.True(h.AutoStart.Enabled);
    }

    [Fact]
    public async Task Invalid_hours_rejected()
    {
        await using var h = await Harness.CreateAsync();
        var s = await h.Settings.GetAsync();
        s.WorkStart = new TimeOnly(18, 0);
        s.WorkEnd = new TimeOnly(9, 0);
        await Assert.ThrowsAsync<ValidationException>(() => h.Settings.SaveAsync(s));
        Assert.Equal(0, h.AutoStart.SetCalls);
    }

    [Fact]
    public async Task No_workdays_rejected()
    {
        await using var h = await Harness.CreateAsync();
        var s = await h.Settings.GetAsync();
        s.WorkDays = DayOfWeekFlags.None;
        await Assert.ThrowsAsync<ValidationException>(() => h.Settings.SaveAsync(s));
    }

    [Fact]
    public async Task Out_of_range_values_rejected_with_all_messages()
    {
        await using var h = await Harness.CreateAsync();
        var s = await h.Settings.GetAsync();
        s.SoundVolume = 101;
        s.SnoozeMinutes = 0;
        var ex = await Assert.ThrowsAsync<ValidationException>(() => h.Settings.SaveAsync(s));
        Assert.Equal(2, ex.Errors.Count);
    }

    [Fact]
    public async Task Save_with_stale_active_profile_keeps_stored_profile()
    {
        await using var h = await Harness.CreateAsync();
        var stale = await h.Settings.GetAsync();
        await h.Profiles.SetActiveAsync(StandFlow.Infrastructure.Persistence.Seed.BeginnerId);

        stale.SoundVolume = 10;
        await h.Settings.SaveAsync(stale);

        var stored = await h.Db.Settings.GetAsync(Ct);
        Assert.Equal(StandFlow.Infrastructure.Persistence.Seed.BeginnerId, stored.ActiveProfileId);
        Assert.Equal(10, stored.SoundVolume);
    }

    [Fact]
    public async Task Set_active_raises_settings_changed()
    {
        await using var h = await Harness.CreateAsync();
        UserSettings? raised = null;
        h.Settings.Changed += (_, v) => raised = v;
        await h.Profiles.SetActiveAsync(StandFlow.Infrastructure.Persistence.Seed.BalancedId);
        Assert.Equal(StandFlow.Infrastructure.Persistence.Seed.BalancedId, raised?.ActiveProfileId);
    }

    [Fact]
    public async Task Autostart_failure_does_not_block_save_or_changed()
    {
        await using var h = await Harness.CreateAsync();
        h.AutoStart.ThrowOnSet = true;
        var s = await h.Settings.GetAsync();
        s.SoundVolume = 15;
        var raised = false;
        h.Settings.Changed += (_, _) => raised = true;

        await h.Settings.SaveAsync(s);

        Assert.True(raised);
        Assert.Equal(15, (await h.Db.Settings.GetAsync(Ct)).SoundVolume);
    }

    [Fact]
    public async Task Undefined_enum_values_rejected()
    {
        await using var h = await Harness.CreateAsync();
        var s = await h.Settings.GetAsync();
        s.Theme = (AppTheme)99;
        s.TransitionMode = (TransitionMode)99;
        var ex = await Assert.ThrowsAsync<ValidationException>(() => h.Settings.SaveAsync(s));
        Assert.Equal(2, ex.Errors.Count);
    }
}
