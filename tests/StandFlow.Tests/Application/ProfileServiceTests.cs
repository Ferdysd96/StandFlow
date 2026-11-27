using Microsoft.Extensions.Logging.Abstractions;
using StandFlow.Application;
using StandFlow.Application.Profiles;
using StandFlow.Application.Sessions;
using StandFlow.Application.Settings;
using StandFlow.Domain;
using StandFlow.Domain.Timer;
using StandFlow.Infrastructure.Persistence;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Application;

public class ProfileServiceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static TimeSpan M(double m) => TimeSpan.FromMinutes(m);

    private sealed class Harness : IAsyncDisposable
    {
        private Harness(TestDb db, FakeClock clock) { Db = db; Clock = clock; }

        public TestDb Db { get; }
        public FakeClock Clock { get; }
        public FakeScheduler Scheduler { get; private set; } = null!;
        public SessionService Session { get; private set; } = null!;
        public ProfileService Profiles { get; private set; } = null!;
        public SettingsGate Gate { get; } = new();

        public static async Task<Harness> CreateAsync()
        {
            var db = await TestDb.CreateAsync();
            var h = new Harness(db, new FakeClock(T0, TestZones.Minus3));
            h.Scheduler = new FakeScheduler(h.Clock);
            h.Session = new SessionService(h.Clock, db.Settings, db.Profiles, db.Activity, db.Snapshots, h.Scheduler,
                new FakeNotificationService(), new FakeSoundPlayer(), NullLogger<SessionService>.Instance);
            h.Profiles = new ProfileService(db.Profiles, db.Settings, h.Session, h.Gate);
            return h;
        }

        public async ValueTask DisposeAsync()
        {
            await Session.DisposeAsync();
            Db.Dispose();
        }
    }

    private const string BuiltInMessage = "Los perfiles integrados no se pueden modificar; duplícalo para personalizarlo.";

    [Fact]
    public async Task Builtin_update_rejected()
    {
        await using var h = await Harness.CreateAsync();
        var p = (await h.Db.Profiles.GetAsync(Seed.BeginnerId, Ct))!;
        p.SittingMinutes = 50;
        var ex = await Assert.ThrowsAsync<ValidationException>(() => h.Profiles.UpdateAsync(p));
        Assert.Equal(BuiltInMessage, ex.Message);
    }

    [Fact]
    public async Task Builtin_delete_rejected()
    {
        await using var h = await Harness.CreateAsync();
        var ex = await Assert.ThrowsAsync<ValidationException>(() => h.Profiles.DeleteAsync(Seed.BeginnerId));
        Assert.Equal(BuiltInMessage, ex.Message);
    }

    [Fact]
    public async Task Active_delete_rejected()
    {
        await using var h = await Harness.CreateAsync();
        await h.Profiles.SetActiveAsync(Seed.CustomId);
        var ex = await Assert.ThrowsAsync<ValidationException>(() => h.Profiles.DeleteAsync(Seed.CustomId));
        Assert.Equal("No puedes eliminar el perfil activo.", ex.Message);
        Assert.NotNull(await h.Db.Profiles.GetAsync(Seed.CustomId, Ct));
    }

    [Fact]
    public async Task Duplicate_names_copia_and_copia2()
    {
        await using var h = await Harness.CreateAsync();
        var first = await h.Profiles.DuplicateAsync(Seed.ModerateId);
        var second = await h.Profiles.DuplicateAsync(Seed.ModerateId);
        Assert.Equal("Moderado (copia)", first.Name);
        Assert.Equal("Moderado (copia 2)", second.Name);
        Assert.False(first.IsBuiltIn);
        Assert.Equal(60, first.SittingMinutes);
    }

    [Fact]
    public async Task Duration_241_rejected()
    {
        await using var h = await Harness.CreateAsync();
        await Assert.ThrowsAsync<ValidationException>(() =>
            h.Profiles.CreateAsync("Largo", new RoutineDurations(M(241), M(30), M(5), true)));
        var ok = await h.Profiles.CreateAsync("Largo", new RoutineDurations(M(240), M(30), M(5), true));
        Assert.Equal(240, ok.SittingMinutes);
    }

    [Fact]
    public async Task Duplicate_name_rejected_case_insensitive()
    {
        await using var h = await Harness.CreateAsync();
        var ex = await Assert.ThrowsAsync<ValidationException>(() =>
            h.Profiles.CreateAsync("moderado", new RoutineDurations(M(60), M(30), M(5), true)));
        Assert.Contains("nombre", ex.Message);
    }

    [Fact]
    public async Task Update_custom_profile_saves_changes()
    {
        await using var h = await Harness.CreateAsync();
        var p = (await h.Db.Profiles.GetAsync(Seed.CustomId, Ct))!;
        p.Name = "Mi rutina";
        p.SittingMinutes = 20;
        await h.Profiles.UpdateAsync(p);
        var saved = (await h.Db.Profiles.GetAsync(Seed.CustomId, Ct))!;
        Assert.Equal("Mi rutina", saved.Name);
        Assert.Equal(20, saved.SittingMinutes);
    }

    [Fact]
    public async Task Set_active_updates_session_durations_for_next_segment()
    {
        await using var h = await Harness.CreateAsync();
        await h.Session.InitializeAsync(Ct);
        await h.Session.StartDayAsync(ActivityType.Sitting);
        await h.Scheduler.RunForAsync(M(10));

        await h.Profiles.SetActiveAsync(Seed.BeginnerId);

        Assert.Equal(M(60), h.Session.Current.Engine.Planned);
        Assert.Equal(Seed.BeginnerId, (await h.Profiles.GetActiveAsync()).Id);

        await h.Session.SkipAsync();
        Assert.Equal(ActivityType.Standing, h.Session.Current.Engine.Current);
        Assert.Equal(M(10), h.Session.Current.Engine.Planned);
    }

    [Fact]
    public async Task Update_active_custom_keeps_current_segment_and_applies_to_next()
    {
        await using var h = await Harness.CreateAsync();
        await h.Profiles.SetActiveAsync(Seed.CustomId);
        await h.Session.InitializeAsync(Ct);
        await h.Session.StartDayAsync(ActivityType.Sitting);
        await h.Scheduler.RunForAsync(M(10));

        var p = (await h.Db.Profiles.GetAsync(Seed.CustomId, Ct))!;
        p.SittingMinutes = 25;
        p.StandingMinutes = 15;
        await h.Profiles.UpdateAsync(p);

        Assert.Equal(M(60), h.Session.Current.Engine.Planned);
        await h.Session.SkipAsync();
        Assert.Equal(ActivityType.Standing, h.Session.Current.Engine.Current);
        Assert.Equal(M(15), h.Session.Current.Engine.Planned);
    }

    [Fact]
    public async Task Delete_custom_inactive_profile_succeeds_and_raises_changed()
    {
        await using var h = await Harness.CreateAsync();
        var raised = 0;
        h.Profiles.Changed += (_, _) => raised++;

        await h.Profiles.DeleteAsync(Seed.CustomId);

        Assert.Null(await h.Db.Profiles.GetAsync(Seed.CustomId, Ct));
        Assert.Equal(1, raised);
    }
}
