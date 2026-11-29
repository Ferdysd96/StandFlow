using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using StandFlow.Application.Settings;
using StandFlow.Domain.Entities;

namespace StandFlow.Infrastructure.Persistence;

public class StandFlowDbContext(DbContextOptions<StandFlowDbContext> options) : DbContext(options)
{
    public DbSet<RoutineProfile> Profiles => Set<RoutineProfile>();
    public DbSet<UserSettings> Settings => Set<UserSettings>();
    public DbSet<WorkDay> WorkDays => Set<WorkDay>();
    public DbSet<ActivitySegment> Segments => Set<ActivitySegment>();
    public DbSet<PauseInterval> Pauses => Set<PauseInterval>();
    public DbSet<TimerSnapshot> Snapshots => Set<TimerSnapshot>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UnixMillisConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<UnixMillisConverter>();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<RoutineProfile>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Name).IsRequired().HasMaxLength(100);
            e.HasData(
                Profile(Seed.BeginnerId, "Principiante", 45, 10, 5, true),
                Profile(Seed.BalancedId, "Equilibrado", 35, 20, 5, true),
                Profile(Seed.ModerateId, "Moderado", 60, 30, 5, true),
                Profile(Seed.CustomId, "Personalizado", 60, 30, 5, false));
        });

        b.Entity<UserSettings>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.DisplayName).IsRequired().HasMaxLength(GreetingName.MaxLength);
            e.Property(x => x.Language).IsRequired().HasMaxLength(10);
            e.HasData(new UserSettings { Id = 1, ActiveProfileId = Seed.ModerateId });
        });

        b.Entity<WorkDay>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.ProfileSnapshot).HasColumnType("TEXT");
            e.HasIndex(x => x.LocalDate);
        });

        b.Entity<ActivitySegment>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.StartUtc);
            e.HasOne<WorkDay>().WithMany().HasForeignKey(x => x.WorkDayId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Pauses).WithOne().HasForeignKey(p => p.SegmentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PauseInterval>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
        });

        b.Entity<TimerSnapshot>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
        });
    }

    private static RoutineProfile Profile(Guid id, string name, int sit, int stand, int move, bool builtIn) => new()
    {
        Id = id, Name = name, SittingMinutes = sit, StandingMinutes = stand,
        MovementMinutes = move, MovementEnabled = true, IsBuiltIn = builtIn,
    };

    public sealed class UnixMillisConverter() : ValueConverter<DateTimeOffset, long>(
        v => v.ToUnixTimeMilliseconds(),
        v => DateTimeOffset.FromUnixTimeMilliseconds(v));
}
