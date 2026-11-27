namespace StandFlow.Domain.Policies;

public enum StatsPeriod { Today, Yesterday, ThisWeek, PreviousWeek, ThisMonth, PreviousMonth, Custom }

public static class DateRangeResolver
{
    public static (DateOnly From, DateOnly To) Resolve(StatsPeriod p, DateOnly today, DateOnly? from = null, DateOnly? to = null)
    {
        switch (p)
        {
            case StatsPeriod.Today:
                return (today, today);
            case StatsPeriod.Yesterday:
            {
                var y = today.AddDays(-1);
                return (y, y);
            }
            case StatsPeriod.ThisWeek:
                return (WeekStart(today), today);
            case StatsPeriod.PreviousWeek:
            {
                var s = WeekStart(today).AddDays(-7);
                return (s, s.AddDays(6));
            }
            case StatsPeriod.ThisMonth:
                return (new DateOnly(today.Year, today.Month, 1), today);
            case StatsPeriod.PreviousMonth:
            {
                var first = new DateOnly(today.Year, today.Month, 1);
                return (first.AddMonths(-1), first.AddDays(-1));
            }
            case StatsPeriod.Custom:
                if (from is null || to is null)
                    throw new ArgumentException("El rango personalizado requiere fecha inicial y final.");
                if (from > to)
                    throw new ArgumentException("La fecha inicial no puede ser posterior a la final.", nameof(from));
                return (from.Value, to.Value);
            default:
                throw new ArgumentOutOfRangeException(nameof(p), p, null);
        }
    }

    private static DateOnly WeekStart(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
}
