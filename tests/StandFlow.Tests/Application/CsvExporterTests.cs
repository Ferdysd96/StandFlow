using System.Globalization;
using System.Reflection;
using System.Text;
using StandFlow.Application.Export;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Application;

public class CsvExporterTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 30, 13, 0, 0, TimeSpan.Zero);
    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static SegmentRecord Seg(SegmentStatus st = SegmentStatus.Completed, EndReason? r = EndReason.PlannedTransition)
        => new(Id, ActivityType.Sitting, Start, Start.AddMinutes(60), 3600, 2730, 870, st, r, false, []);

    private static async Task<byte[]> Export(params SegmentRecord[] segs)
    {
        using var ms = new MemoryStream();
        await CsvExporter.WriteAsync(ms, segs, TestZones.Minus3);
        return ms.ToArray();
    }

    private static string[] Lines(byte[] bytes) => new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3).Split("\r\n");

    [Fact]
    public async Task Csv_header_and_bom()
    {
        var bytes = await Export();

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3));
        Assert.Equal("Id;Fecha;Actividad;Inicio;Fin;PlanificadoMin;RealMin;PausadoMin;Estado;Motivo;Editado", Lines(bytes)[0]);
    }

    [Fact]
    public async Task Csv_row_format()
    {
        var lines = Lines(await Export(Seg()));

        Assert.Equal(
            "11111111-1111-1111-1111-111111111111;2026-11-30;Sentado;2026-11-30T10:00:00;2026-11-30T11:00:00;60,0;45,5;14,5;Completada;Transición planificada;No",
            lines[1]);
        Assert.Equal("", lines[2]);
    }

    [Fact]
    public async Task Csv_in_progress_has_empty_reason_and_edited_flag()
    {
        var seg = Seg(SegmentStatus.InProgress, null) with { IsManuallyEdited = true };

        Assert.EndsWith(";En curso;;Sí", Lines(await Export(seg))[1]);
    }

    [Fact]
    public void Csv_escapes_quotes()
    {
        var method = typeof(CsvExporter).GetMethod("Escape", BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal("\"a;b\"", method.Invoke(null, ["a;b", ";"]));
        Assert.Equal("\"di \"\"hola\"\"\"", method.Invoke(null, ["di \"hola\"", ";"]));
        Assert.Equal("\"l1\r\nl2\"", method.Invoke(null, ["l1\r\nl2", ";"]));
        Assert.Equal("plano", method.Invoke(null, ["plano", ";"]));
        Assert.Equal("\"a,b\"", method.Invoke(null, ["a,b", ","]));
        Assert.Equal("a;b", method.Invoke(null, ["a;b", ","]));
    }

    [Fact]
    public async Task Csv_uses_list_separator_and_decimals_of_the_format_culture()
    {
        using var _ = TestCulture.Use("es", "en-US");

        var lines = Lines(await Export(Seg()));

        Assert.Equal("Id,Fecha,Actividad,Inicio,Fin,PlanificadoMin,RealMin,PausadoMin,Estado,Motivo,Editado", lines[0]);
        Assert.Equal(
            "11111111-1111-1111-1111-111111111111,2026-11-30,Sentado,2026-11-30T10:00:00,2026-11-30T11:00:00,60.0,45.5,14.5,Completada,Transición planificada,No",
            lines[1]);
    }

    [Fact]
    public async Task Csv_takes_separator_and_decimals_from_the_explicit_format_culture_but_texts_from_the_ui_language()
    {
        using var _ = TestCulture.Use("en", "en-US");
        using var ms = new MemoryStream();

        await CsvExporter.WriteAsync(ms, [Seg()], TestZones.Minus3, CultureInfo.GetCultureInfo("es-CL"));

        var bytes = ms.ToArray();
        var lines = Lines(bytes);
        Assert.Equal("Id;Date;Activity;Start;End;PlannedMin;ActualMin;PausedMin;Status;Reason;Edited", lines[0]);
        Assert.Equal(
            "11111111-1111-1111-1111-111111111111;2026-11-30;Sitting;2026-11-30T10:00:00;2026-11-30T11:00:00;60,0;45,5;14,5;Completed;Planned transition;No",
            lines[1]);
    }
}
