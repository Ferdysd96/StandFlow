using StandFlow.Application.History;
using StandFlow.Domain;
using static StandFlow.Tests.Application.HistoryHarness;

namespace StandFlow.Tests.Application;

public class HistoryServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SegmentEdit Edit(Guid id, DateTime start, DateTime end, SegmentStatus st = SegmentStatus.Completed)
        => new(id, ActivityType.Sitting, start, end, st);

    [Fact]
    public async Task Edit_clips_pauses()
    {
        await using var h = await CreateAsync();
        var id = await h.SeedAsync(10, 0, 11, 0, (10, 20, 10, 30), (10, 50, 11, 0));
        var changed = 0;
        h.History.Changed += (_, _) => changed++;

        Assert.Equal(EditError.None, await h.History.EditAsync(Edit(id, Local(10), Local(10, 55))));

        var seg = await h.Db.Activity.GetSegmentAsync(id, Ct);
        Assert.NotNull(seg);
        var pauses = seg.Pauses.OrderBy(p => p.StartUtc).ToList();
        Assert.Equal(2, pauses.Count);
        Assert.Equal((Utc(10, 20), Utc(10, 30)), (pauses[0].StartUtc, pauses[0].EndUtc));
        Assert.Equal((Utc(10, 50), Utc(10, 55)), (pauses[1].StartUtc, pauses[1].EndUtc));
        Assert.Equal(900, seg.PausedSeconds);
        Assert.Equal(2400, seg.ActualSeconds);
        Assert.True(seg.IsManuallyEdited);
        Assert.Equal(1, changed);
    }

    [Fact]
    public async Task Edit_drops_pause_outside()
    {
        await using var h = await CreateAsync();
        var id = await h.SeedAsync(10, 0, 11, 0, (10, 20, 10, 30), (10, 50, 11, 0));

        Assert.Equal(EditError.None, await h.History.EditAsync(Edit(id, Local(10), Local(10, 40), SegmentStatus.EndedEarly)));

        var seg = await h.Db.Activity.GetSegmentAsync(id, Ct);
        Assert.NotNull(seg);
        Assert.Single(seg.Pauses);
        Assert.Equal(600, seg.PausedSeconds);
        Assert.Equal(1800, seg.ActualSeconds);
        Assert.Equal(SegmentStatus.EndedEarly, seg.Status);
    }

    [Fact]
    public async Task Edit_overlap_rejected()
    {
        await using var h = await CreateAsync();
        var a = await h.SeedAsync(10, 0, 11, 0);
        await h.SeedAsync(11, 0, 12, 0);

        Assert.Equal(EditError.Overlaps, await h.History.EditAsync(Edit(a, Local(10), Local(11, 30))));
        Assert.Equal(EditError.None, await h.History.EditAsync(Edit(a, Local(9, 30), Local(11))));
    }

    [Fact]
    public async Task Edit_end_before_start()
    {
        await using var h = await CreateAsync();
        var id = await h.SeedAsync(10, 0, 11, 0);

        Assert.Equal(EditError.EndBeforeStart, await h.History.EditAsync(Edit(id, Local(11), Local(10))));
        Assert.Equal(EditError.EndBeforeStart, await h.History.EditAsync(Edit(id, Local(10), Local(10))));
        Assert.Equal(EditError.NotFound, await h.History.EditAsync(Edit(Guid.NewGuid(), Local(10), Local(11))));
    }

    [Fact]
    public async Task Edit_in_progress_rejected()
    {
        await using var h = await CreateAsync();
        var past = await h.SeedAsync(7, 0, 8, 0);
        await h.Session.InitializeAsync(Ct);
        await h.Session.StartDayAsync(ActivityType.Sitting);
        var liveId = h.Session.Current.Engine.SegmentId!.Value;
        h.Clock.Advance(TimeSpan.FromMinutes(10));
        await h.Session.RefreshTodayAsync();

        Assert.Equal(EditError.InProgress, await h.History.EditAsync(Edit(liveId, Local(9), Local(9, 5))));
        Assert.Equal(EditError.InProgress, await h.History.EditAsync(Edit(past, Local(7), Local(8), SegmentStatus.InProgress)));

        // Un segmento cerrado no puede invadir el que está en curso (09:00 en adelante).
        Assert.Equal(EditError.Overlaps, await h.History.EditAsync(Edit(past, Local(7), Local(9, 5))));
    }

    [Fact]
    public async Task Delete_ok_and_in_progress_rejected()
    {
        await using var h = await CreateAsync();
        var id = await h.SeedAsync(7, 0, 8, 0);
        await h.Session.InitializeAsync(Ct);
        await h.Session.StartDayAsync(ActivityType.Sitting);
        var liveId = h.Session.Current.Engine.SegmentId!.Value;
        var changed = 0;
        h.History.Changed += (_, _) => changed++;

        Assert.Equal(EditError.InProgress, await h.History.DeleteAsync(liveId));
        Assert.Equal(EditError.None, await h.History.DeleteAsync(id));
        Assert.Equal(EditError.NotFound, await h.History.DeleteAsync(id));
        Assert.Null(await h.Db.Activity.GetSegmentAsync(id, Ct));
        Assert.Equal(1, changed);
    }

    [Fact]
    public async Task Get_returns_range_ordered_with_live_segment()
    {
        await using var h = await CreateAsync();
        var b = await h.SeedAsync(7, 30, 8, 0);
        var a = await h.SeedAsync(7, 0, 7, 30);
        await h.Session.InitializeAsync(Ct);
        await h.Session.StartDayAsync(ActivityType.Standing);
        h.Clock.Advance(TimeSpan.FromMinutes(5));
        await h.Session.RefreshTodayAsync();

        var list = await h.History.GetAsync(Day, Day);
        Assert.Equal(3, list.Count);
        Assert.Equal([a, b], list.Take(2).Select(r => r.Id));
        Assert.Equal(SegmentStatus.InProgress, list[2].Status);
        Assert.Equal(Utc(9, 5), list[2].EndUtc);
        Assert.Empty(await h.History.GetAsync(Day.AddDays(1), Day.AddDays(1)));
    }
}
