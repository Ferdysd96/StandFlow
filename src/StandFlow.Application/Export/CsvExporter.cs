using System.Globalization;
using System.Text;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;

namespace StandFlow.Application.Export;

/// <summary>Exporta segmentos a CSV: UTF-8 con BOM, separador ';' y CRLF (Excel es-CL).</summary>
public static class CsvExporter
{
    private static readonly CultureInfo Cl = CultureInfo.GetCultureInfo("es-CL");
    private const string Header = "Id;Fecha;Actividad;Inicio;Fin;PlanificadoMin;RealMin;PausadoMin;Estado;Motivo;Editado";

    public static async Task WriteAsync(Stream output, IEnumerable<SegmentRecord> segs, TimeZoneInfo zone)
    {
        var sb = new StringBuilder();
        sb.Append(Header).Append("\r\n");
        foreach (var s in segs)
        {
            var start = TimeZoneInfo.ConvertTime(s.StartUtc, zone);
            var end = TimeZoneInfo.ConvertTime(s.EndUtc, zone);
            var fields = new[]
            {
                s.Id.ToString("D"),
                start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                s.Type switch { ActivityType.Sitting => "Sentado", ActivityType.Standing => "De pie", _ => "Movimiento" },
                start.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
                end.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
                Minutes(s.PlannedSeconds),
                Minutes(s.ActualSeconds),
                Minutes(s.PausedSeconds),
                StatusText(s.Status),
                ReasonText(s.EndReason),
                s.IsManuallyEdited ? "Sí" : "No",
            };
            sb.Append(string.Join(';', fields.Select(Escape))).Append("\r\n");
        }

        var bytes = new UTF8Encoding(false).GetBytes(sb.ToString());
        await output.WriteAsync(Encoding.UTF8.GetPreamble());
        await output.WriteAsync(bytes);
        await output.FlushAsync();
    }

    private static string Minutes(int seconds) => (seconds / 60.0).ToString("F1", Cl);

    private static string StatusText(SegmentStatus s) => s switch
    {
        SegmentStatus.Completed => "Completada",
        SegmentStatus.EndedEarly => "Terminada antes",
        SegmentStatus.Skipped => "Omitida",
        SegmentStatus.Interrupted => "Interrumpida",
        _ => "En curso",
    };

    private static string ReasonText(EndReason? r) => r switch
    {
        EndReason.PlannedTransition => "Transición planificada",
        EndReason.AutoTransition => "Transición automática",
        EndReason.Skip => "Saltada",
        EndReason.ManualSwitch => "Cambio manual",
        EndReason.Reset => "Reinicio",
        EndReason.DayEnded => "Fin de jornada",
        EndReason.DayAutoEnded => "Fin automático",
        EndReason.RecoveredAfterCrash => "Recuperación",
        _ => "",
    };

    private static string Escape(string v) =>
        v.AsSpan().IndexOfAny(";\"\r\n") >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
}
