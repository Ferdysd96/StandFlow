using Microsoft.Extensions.Logging.Abstractions;
using StandFlow.Application.History;
using StandFlow.Application.Sessions;
using StandFlow.Application.Statistics;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Application;

/// <summary>Historial y estadísticas sobre SQLite en memoria; reloj en UTC-3, lunes 30-11-2026 09:00 local.</summary>
internal sealed class HistoryHarness : IAsyncDisposable
{
    public static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Day = new(2026, 11, 30);

    private Guid? _dayId;

    private HistoryHarness(TestDb db)
    {
        Db = db;
        Clock = new FakeClock(T0, TestZones.Minus3);
        Session = new SessionService(Clock, db.Settings, db.Profiles, db.Activity, db.Snapshots,
            new FakeScheduler(Clock), new FakeNotificationService(), new FakeSoundPlayer(),
            NullLogger<SessionService>.Instance);
        History = new HistoryService(db.Activity, Session, Clock);
        Stats = new StatisticsService(db.Activity, db.Settings, Session, Clock);
    }

    public TestDb Db { get; }
    public FakeClock Clock { get; }
    public SessionService Session { get; }
    public HistoryService History { get; }
    public StatisticsService Stats { get; }

    public static async Task<HistoryHarness> CreateAsync() => new(await TestDb.CreateAsync());

    /// <summary>Hora local del lunes 30-11-2026 (UTC-3) como DateTime sin tipo.</summary>
    public static DateTime Local(int h, int m = 0) => new(2026, 11, 30, h, m, 0, DateTimeKind.Unspecified);

    public static DateTimeOffset Utc(int localH, int localM = 0) => new(Local(localH, localM).AddHours(3), TimeSpan.Zero);

    /// <summary>Segmento cerrado Sitting en hora local con pausas (hora y minuto de inicio y fin).</summary>
    public async Task<Guid> SeedAsync(int sh, int sm, int eh, int em, params (int Sh, int Sm, int Eh, int Em)[] pauses)
    {
        var dayId = await EnsureDayAsync();
        var id = Guid.NewGuid();
        var start = Utc(sh, sm);
        var end = Utc(eh, em);
        var paused = TimeSpan.Zero;
        var list = new List<PauseInterval>();
        foreach (var p in pauses)
        {
            var ps = Utc(p.Sh, p.Sm);
            var pe = Utc(p.Eh, p.Em);
            paused += pe - ps;
            list.Add(new PauseInterval { Id = Guid.NewGuid(), SegmentId = id, StartUtc = ps, EndUtc = pe, Reason = PauseReason.Manual });
        }

        await Db.Activity.UpsertSegmentAsync(new ActivitySegment
        {
            Id = id, WorkDayId = dayId, Type = ActivityType.Sitting, StartUtc = start, EndUtc = end,
            PlannedSeconds = 3600, ActualSeconds = (int)(end - start - paused).TotalSeconds,
            PausedSeconds = (int)paused.TotalSeconds, Status = SegmentStatus.Completed,
            EndReason = EndReason.PlannedTransition, Pauses = list,
        });
        return id;
    }

    private async Task<Guid> EnsureDayAsync()
    {
        if (_dayId is { } d) return d;
        var day = new WorkDay { Id = Guid.NewGuid(), LocalDate = Day, StartedUtc = Utc(0), ProfileSnapshot = "{}" };
        await Db.Activity.AddWorkDayAsync(day);
        _dayId = day.Id;
        return day.Id;
    }

    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync();
        Db.Dispose();
    }
}
