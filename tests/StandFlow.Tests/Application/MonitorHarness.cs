using Microsoft.Extensions.Logging.Abstractions;
using StandFlow.Application.Monitoring;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Application;

/// <summary>Sesión real sobre SQLite en memoria con reloj, programador, input y eventos de sistema falsos (UTC-3).</summary>
internal sealed class MonitorHarness : IAsyncDisposable
{
    private readonly List<IDisposable> _monitors = [];

    private MonitorHarness(TestDb db, FakeClock clock)
    {
        Db = db;
        Clock = clock;
        Scheduler = new FakeScheduler(clock);
        Notifications = new FakeNotificationService();
        Sound = new FakeSoundPlayer();
        Idle = new FakeIdleDetector(clock);
        Events = new FakeSystemEvents();
        TimeZone = new FakeTimeZoneRefresher();
        Session = new SessionService(clock, db.Settings, db.Profiles, db.Activity, db.Snapshots, Scheduler,
            Notifications, Sound, NullLogger<SessionService>.Instance);
    }

    public TestDb Db { get; }
    public FakeClock Clock { get; }
    public FakeScheduler Scheduler { get; }
    public FakeNotificationService Notifications { get; }
    public FakeSoundPlayer Sound { get; }
    public FakeIdleDetector Idle { get; }
    public FakeSystemEvents Events { get; }
    public FakeTimeZoneRefresher TimeZone { get; }
    public SessionService Session { get; }

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Instante UTC de una hora local (UTC-3) del lunes 30-11-2026 (+<paramref name="dayOffset"/> días).</summary>
    public static DateTimeOffset LocalUtc(int h, int m = 0, int s = 0, int dayOffset = 0) =>
        new DateTimeOffset(2026, 11, 30, h, m, s, TimeSpan.FromHours(-3)).AddDays(dayOffset).ToUniversalTime();

    public static async Task<MonitorHarness> CreateAsync(DateTimeOffset startUtc, Action<UserSettings>? configure = null)
    {
        var db = await TestDb.CreateAsync();
        if (configure is not null)
        {
            var s = await db.Settings.GetAsync(Ct);
            configure(s);
            await db.Settings.SaveAsync(s, Ct);
        }

        var h = new MonitorHarness(db, new FakeClock(startUtc, TestZones.Minus3));
        await h.Session.InitializeAsync(Ct);
        return h;
    }

    public Task StartDayAsync() => Session.StartDayAsync(ActivityType.Sitting);

    public IdleMonitor IdleMonitor()
    {
        var m = new IdleMonitor(Session, Idle, Clock, Scheduler, NullLogger<IdleMonitor>.Instance);
        _monitors.Add(m);
        m.Start();
        return m;
    }

    public SystemEventsBridge Bridge()
    {
        var b = new SystemEventsBridge(Events, Session, TimeZone, NullLogger<SystemEventsBridge>.Instance);
        _monitors.Add(b);
        b.Start();
        return b;
    }

    public WorkdayGuard Guard(bool appJustStarted = true)
    {
        var g = new WorkdayGuard(Session, Clock, Idle, Scheduler, Notifications, Sound, Events, TimeZone,
            NullLogger<WorkdayGuard>.Instance);
        _monitors.Add(g);
        g.Start(appJustStarted);
        return g;
    }

    public Task RunDueAsync() => Scheduler.RunDueAsync(Clock.UtcNow);

    public Task RunForAsync(TimeSpan span) => Scheduler.RunForAsync(span);

    public async ValueTask DisposeAsync()
    {
        foreach (var m in _monitors) m.Dispose();
        await Session.DisposeAsync();
        Db.Dispose();
    }
}
