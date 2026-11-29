using System.Globalization;
using System.Text;
using StandFlow.Application.Resources;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;

namespace StandFlow.Application.Export;

/// <summary>
/// Exporta segmentos a CSV: UTF-8 con BOM y CRLF. Los textos van en el idioma activo y el separador de campos y
/// los decimales siguen la cultura de formatos (Excel abre bien el archivo en la región del usuario).
/// </summary>
public static class CsvExporter
{
    public static async Task WriteAsync(Stream output, IEnumerable<SegmentRecord> segs, TimeZoneInfo zone)
    {
        var culture = CultureInfo.CurrentCulture;
        var separator = culture.TextInfo.ListSeparator;
        var sb = new StringBuilder();
        sb.Append(string.Join(separator, Messages.CsvColumns.Split('|'))).Append("\r\n");
        foreach (var s in segs)
        {
            var start = TimeZoneInfo.ConvertTime(s.StartUtc, zone);
            var end = TimeZoneInfo.ConvertTime(s.EndUtc, zone);
            var fields = new[]
            {
                s.Id.ToString("D"),
                start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                s.Type switch
                {
                    ActivityType.Sitting => Messages.ActivitySitting,
                    ActivityType.Standing => Messages.ActivityStanding,
                    _ => Messages.ActivityMovement,
                },
                start.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
                end.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
                Minutes(s.PlannedSeconds, culture),
                Minutes(s.ActualSeconds, culture),
                Minutes(s.PausedSeconds, culture),
                StatusText(s.Status),
                ReasonText(s.EndReason),
                s.IsManuallyEdited ? Messages.CsvYes : Messages.CsvNo,
            };
            sb.Append(string.Join(separator, fields.Select(f => Escape(f, separator)))).Append("\r\n");
        }

        var bytes = new UTF8Encoding(false).GetBytes(sb.ToString());
        await output.WriteAsync(Encoding.UTF8.GetPreamble());
        await output.WriteAsync(bytes);
        await output.FlushAsync();
    }

    private static string Minutes(int seconds, CultureInfo culture) => (seconds / 60.0).ToString("F1", culture);

    private static string StatusText(SegmentStatus s) => s switch
    {
        SegmentStatus.Completed => Messages.CsvStatusCompleted,
        SegmentStatus.EndedEarly => Messages.CsvStatusEndedEarly,
        SegmentStatus.Skipped => Messages.CsvStatusSkipped,
        SegmentStatus.Interrupted => Messages.CsvStatusInterrupted,
        _ => Messages.CsvStatusInProgress,
    };

    private static string ReasonText(EndReason? r) => r switch
    {
        EndReason.PlannedTransition => Messages.CsvReasonPlannedTransition,
        EndReason.AutoTransition => Messages.CsvReasonAutoTransition,
        EndReason.Skip => Messages.CsvReasonSkip,
        EndReason.ManualSwitch => Messages.CsvReasonManualSwitch,
        EndReason.Reset => Messages.CsvReasonReset,
        EndReason.DayEnded => Messages.CsvReasonDayEnded,
        EndReason.DayAutoEnded => Messages.CsvReasonDayAutoEnded,
        EndReason.RecoveredAfterCrash => Messages.CsvReasonRecoveredAfterCrash,
        _ => "",
    };

    private static string Escape(string v, string separator) =>
        v.Contains(separator, StringComparison.Ordinal) || v.AsSpan().IndexOfAny("\"\r\n") >= 0
            ? "\"" + v.Replace("\"", "\"\"") + "\""
            : v;
}
