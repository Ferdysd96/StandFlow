using System.Globalization;
using System.Text;
using StandFlow.Application.Resources;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;

namespace StandFlow.Application.Export;

/// <summary>
/// Exporta segmentos a CSV: UTF-8 con BOM y CRLF. Los textos y encabezados van en el idioma activo de la app
/// (<see cref="CultureInfo.CurrentUICulture"/>); el separador de campos y los decimales salen de
/// <paramref name="formatCulture"/>, que debe ser la cultura de formatos de Windows, porque Excel separa columnas
/// con el separador de lista de la configuración regional del sistema y no con el idioma elegido en la app.
/// </summary>
public static class CsvExporter
{
    /// <param name="formatCulture">
    /// Cultura de la que salen separador y decimales; null usa <see cref="CultureInfo.CurrentCulture"/>.
    /// </param>
    public static async Task WriteAsync(
        Stream output, IEnumerable<SegmentRecord> segs, TimeZoneInfo zone, CultureInfo? formatCulture = null)
    {
        var culture = formatCulture ?? CultureInfo.CurrentCulture;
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
