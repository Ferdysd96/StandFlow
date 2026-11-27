namespace StandFlow.Domain.Statistics;

public sealed record DayStats(DateOnly Date, TimeSpan Sitting, TimeSpan Standing, TimeSpan Movement, bool StandingGoalMet);

public sealed record StatisticsResult(
    DateOnly From, DateOnly To,
    TimeSpan TotalSitting, TimeSpan TotalStanding, TimeSpan TotalMovement,
    TimeSpan AvgSitting, TimeSpan AvgStanding, TimeSpan AvgMovement,
    int DaysWithActivity, int GoalsMet,
    int Completed, int Skipped, int EndedEarly, double CompliancePercent,
    IReadOnlyList<DayStats> Days);
