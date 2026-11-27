namespace StandFlow.Domain;

public enum SegmentStatus { InProgress, Completed, EndedEarly, Skipped, Interrupted }

public enum EndReason
{
    PlannedTransition, AutoTransition, Skip, ManualSwitch, Reset, DayEnded, DayAutoEnded, RecoveredAfterCrash
}

public enum PauseReason { Manual, Idle, Lock, Suspend, AppClosed, Recovery }

public enum TimerState { Idle, Running, Paused, AwaitingConfirmation }

public enum TransitionMode { ManualConfirm, Auto }

public enum AppTheme { System, Light, Dark }

public enum NotificationKind { EarlyReminder, TransitionDue, TransitionReminder }

[Flags]
public enum DayOfWeekFlags
{
    None = 0,
    Monday = 1,
    Tuesday = 2,
    Wednesday = 4,
    Thursday = 8,
    Friday = 16,
    Saturday = 32,
    Sunday = 64,
}
