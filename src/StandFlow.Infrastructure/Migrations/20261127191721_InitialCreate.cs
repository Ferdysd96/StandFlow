using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace StandFlow.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Profiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    SittingMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    StandingMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    MovementMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    MovementEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsBuiltIn = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Profiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    ActiveProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    WorkDays = table.Column<int>(type: "INTEGER", nullable: false),
                    WorkStart = table.Column<TimeOnly>(type: "TEXT", nullable: false),
                    WorkEnd = table.Column<TimeOnly>(type: "TEXT", nullable: false),
                    DailyStandingGoalMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    DailyMovementGoalMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    TransitionMode = table.Column<int>(type: "INTEGER", nullable: false),
                    Theme = table.Column<int>(type: "INTEGER", nullable: false),
                    SoundEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    SoundVolume = table.Column<int>(type: "INTEGER", nullable: false),
                    EarlyReminderMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    SnoozeMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    IdleAutoPause = table.Column<bool>(type: "INTEGER", nullable: false),
                    IdleThresholdMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    PauseOnLock = table.Column<bool>(type: "INTEGER", nullable: false),
                    StartWithWindows = table.Column<bool>(type: "INTEGER", nullable: false),
                    MinimizeToTrayOnClose = table.Column<bool>(type: "INTEGER", nullable: false),
                    NotifyOutsideWorkHours = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Settings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Snapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    EngineJson = table.Column<string>(type: "TEXT", nullable: false),
                    LastCheckpointUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ExitedCleanly = table.Column<bool>(type: "INTEGER", nullable: false),
                    ExitedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Snapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WorkDays",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    StartedUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    EndedUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ProfileSnapshot = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkDays", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Segments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WorkDayId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Type = table.Column<int>(type: "INTEGER", nullable: false),
                    StartUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    EndUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    PlannedSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    ActualSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    PausedSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    EndReason = table.Column<int>(type: "INTEGER", nullable: true),
                    IsManuallyEdited = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Segments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Segments_WorkDays_WorkDayId",
                        column: x => x.WorkDayId,
                        principalTable: "WorkDays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Pauses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SegmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StartUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    EndUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    Reason = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pauses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Pauses_Segments_SegmentId",
                        column: x => x.SegmentId,
                        principalTable: "Segments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Profiles",
                columns: new[] { "Id", "IsBuiltIn", "MovementEnabled", "MovementMinutes", "Name", "SittingMinutes", "StandingMinutes" },
                values: new object[,]
                {
                    { new Guid("a1b2c3d4-0001-4000-8000-000000000001"), true, true, 5, "Principiante", 45, 10 },
                    { new Guid("a1b2c3d4-0002-4000-8000-000000000002"), true, true, 5, "Equilibrado", 35, 20 },
                    { new Guid("a1b2c3d4-0003-4000-8000-000000000003"), true, true, 5, "Moderado", 60, 30 },
                    { new Guid("a1b2c3d4-0004-4000-8000-000000000004"), false, true, 5, "Personalizado", 60, 30 }
                });

            migrationBuilder.InsertData(
                table: "Settings",
                columns: new[] { "Id", "ActiveProfileId", "DailyMovementGoalMinutes", "DailyStandingGoalMinutes", "EarlyReminderMinutes", "IdleAutoPause", "IdleThresholdMinutes", "MinimizeToTrayOnClose", "NotifyOutsideWorkHours", "PauseOnLock", "SnoozeMinutes", "SoundEnabled", "SoundVolume", "StartWithWindows", "Theme", "TransitionMode", "WorkDays", "WorkEnd", "WorkStart" },
                values: new object[] { 1, new Guid("a1b2c3d4-0003-4000-8000-000000000003"), 0, 120, 1, true, 5, true, false, true, 5, true, 70, true, 0, 0, 31, new TimeOnly(18, 0, 0), new TimeOnly(9, 0, 0) });

            migrationBuilder.CreateIndex(
                name: "IX_Pauses_SegmentId",
                table: "Pauses",
                column: "SegmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Segments_StartUtc",
                table: "Segments",
                column: "StartUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Segments_WorkDayId",
                table: "Segments",
                column: "WorkDayId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkDays_LocalDate",
                table: "WorkDays",
                column: "LocalDate");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Pauses");

            migrationBuilder.DropTable(
                name: "Profiles");

            migrationBuilder.DropTable(
                name: "Settings");

            migrationBuilder.DropTable(
                name: "Snapshots");

            migrationBuilder.DropTable(
                name: "Segments");

            migrationBuilder.DropTable(
                name: "WorkDays");
        }
    }
}
