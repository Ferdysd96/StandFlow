using StandFlow.Application.History;
using StandFlow.Domain;
using static StandFlow.Tests.Application.HistoryHarness;

namespace StandFlow.Tests.Application;

public class HistoryServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SegmentEdit Edit(Guid id, DateTime start, DateTime end, SegmentStatus st = SegmentStatus.Completed)
        => new(id, ActivityType.Sitting, start, end, st);

    /// <summary>Harness con el reloj a las 19:00 locales: los segmentos sembrados (07:00–12:00) ya son pasado.</summary>
    private static async Task<HistoryHarness> CreateAfterHoursAsync()
    {
        var h = await CreateAsync();
        h.Clock.Advance(TimeSpan.FromHours(10));
        return h;
    }

    [Fact]
    public async Task Edit_clips_pauses()
    {
        await using var h = await CreateAfterHoursAsync();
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
        await using var h = await CreateAfterHoursAsync();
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
        await using var h = await CreateAfterHoursAsync();
        var a = await h.SeedAsync(10, 0, 11, 0);
        await h.SeedAsync(11, 0, 12, 0);

        Assert.Equal(EditError.Overlaps, await h.History.EditAsync(Edit(a, Local(10), Local(11, 30))));
        Assert.Equal(EditError.None, await h.History.EditAsync(Edit(a, Local(9, 30), Local(11))));
    }

    [Fact]
    public async Task Edit_end_before_start()
    {
        await using var h = await CreateAfterHoursAsync();
        var id = await h.SeedAsync(10, 0, 11, 0);

        Assert.Equal(EditError.EndBeforeStart, await h.History.EditAsync(Edit(id, Local(11), Local(10))));
        Assert.Equal(EditError.EndBeforeStart, await h.History.EditAsync(Edit(id, Local(10), Local(10))));
        Assert.Equal(EditError.NotFound, await h.History.EditAsync(Edit(Guid.NewGuid(), Local(10), Local(11))));
    }

    [Fact]
    public async Task Edit_end_in_the_future_rejected()
    {
        await using var h = await CreateAfterHoursAsync();   // ahora = 19:00 locales
        var id = await h.SeedAsync(10, 0, 11, 0);
        var changed = 0;
        h.History.Changed += (_, _) => changed++;

        Assert.Equal(EditError.EndInFuture, await h.History.EditAsync(Edit(id, Local(10), Local(19, 1))));
        Assert.Equal(EditError.EndInFuture,
            await h.History.EditAsync(Edit(id, Local(10), new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Unspecified))));

        // El rechazo no toca el registro ni avisa de cambios.
        var untouched = await h.Db.Activity.GetSegmentAsync(id, Ct);
        Assert.Equal(Utc(11), untouched!.EndUtc);
        Assert.False(untouched.IsManuallyEdited);
        Assert.Equal(0, changed);

        // Justo "ahora" sí vale: el fin no es posterior al presente.
        Assert.Equal(EditError.None, await h.History.EditAsync(Edit(id, Local(10), Local(19))));
        Assert.Equal(Utc(19), (await h.Db.Activity.GetSegmentAsync(id, Ct))!.EndUtc);
        Assert.Equal(1, changed);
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

    [Fact]
    public async Task Edit_type_only_keeps_subsecond_instants_and_contiguity()
    {
        await using var h = await CreateAfterHoursAsync();
        var a = await h.SeedAsync(10, 0, 11, 0);
        var b = await h.SeedAsync(11, 0, 12, 0);
        var boundary = Utc(11) + TimeSpan.FromMilliseconds(400);
        var segA = (await h.Db.Activity.GetSegmentAsync(a, Ct))!;
        segA.EndUtc = boundary;
        await h.Db.Activity.UpsertSegmentAsync(segA, Ct);
        var segB = (await h.Db.Activity.GetSegmentAsync(b, Ct))!;
        segB.StartUtc = boundary;
        await h.Db.Activity.UpsertSegmentAsync(segB, Ct);

        // El diálogo envía 11:00:00 (sin sub-segundos): no debe solaparse con A ni mover el instante.
        var edit = new SegmentEdit(b, ActivityType.Standing, Local(11), Local(12), SegmentStatus.EndedEarly);
        Assert.Equal(EditError.None, await h.History.EditAsync(edit));

        var after = (await h.Db.Activity.GetSegmentAsync(b, Ct))!;
        Assert.Equal(boundary, after.StartUtc);
        Assert.Equal(Utc(12), after.EndUtc);
        Assert.Equal(ActivityType.Standing, after.Type);
        Assert.Equal(SegmentStatus.EndedEarly, after.Status);
    }

    [Fact]
    public async Task Edit_status_only_in_ambiguous_hour_keeps_first_occurrence()
    {
        await using var h = await CreateAsync();
        // Zona UTC con fin de horario de verano el 30-11-2026: de 02:00 (verano) a 01:00 → 01:00-02:00 ocurre dos veces.
        h.Clock.LocalZone = TimeZoneInfo.CreateCustomTimeZone("T-DST", TimeSpan.Zero, "T-DST", "T-DST", "T-DST-D",
        [
            TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 11, 30)),
        ]);
        var id = await h.SeedAsync(10, 0, 11, 0);
        // Primera ocurrencia (verano, +1): 01:30-01:50 local = 00:30-00:50 UTC.
        var first = new DateTimeOffset(2026, 11, 30, 0, 30, 0, TimeSpan.Zero);
        var seg = (await h.Db.Activity.GetSegmentAsync(id, Ct))!;
        seg.StartUtc = first;
        seg.EndUtc = first.AddMinutes(20);
        await h.Db.Activity.UpsertSegmentAsync(seg, Ct);

        var start = new DateTime(2026, 11, 30, 1, 30, 0);
        var edit = new SegmentEdit(id, ActivityType.Sitting, start, start.AddMinutes(20), SegmentStatus.Skipped);
        Assert.Equal(EditError.None, await h.History.EditAsync(edit));

        var after = (await h.Db.Activity.GetSegmentAsync(id, Ct))!;
        Assert.Equal(first, after.StartUtc);
        Assert.Equal(first.AddMinutes(20), after.EndUtc);
        Assert.Equal(SegmentStatus.Skipped, after.Status);
    }
}
