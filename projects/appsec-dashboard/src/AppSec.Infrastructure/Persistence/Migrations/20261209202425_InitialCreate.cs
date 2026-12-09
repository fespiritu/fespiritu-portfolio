using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AppSec.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Scanners",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    IsRealTool = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Scanners", x => x.Id);
                    table.CheckConstraint("CK_Scanners_Type", "[Type] BETWEEN 0 AND 3");
                });

            migrationBuilder.CreateTable(
                name: "Teams",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Contact = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Teams", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Applications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    InternetFacing = table.Column<bool>(type: "bit", nullable: false),
                    HandlesSensitiveData = table.Column<bool>(type: "bit", nullable: false),
                    OwningTeamId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Applications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Applications_Teams_OwningTeamId",
                        column: x => x.OwningTeamId,
                        principalTable: "Teams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Findings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Remediation = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ApplicationId = table.Column<int>(type: "int", nullable: false),
                    RuleId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Cwe = table.Column<int>(type: "int", nullable: false),
                    Owasp2021 = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Owasp2025 = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    CvssScore = table.Column<decimal>(type: "decimal(3,1)", precision: 3, scale: 1, nullable: false),
                    CvssVector = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ExploitAvailable = table.Column<bool>(type: "bit", nullable: false),
                    KnownExploited = table.Column<bool>(type: "bit", nullable: false),
                    Location = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Fingerprint = table.Column<string>(type: "char(32)", unicode: false, fixedLength: true, maxLength: 32, nullable: false),
                    Severity = table.Column<int>(type: "int", nullable: false),
                    PriorityScore = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    FloorApplied = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    AssignedTeamId = table.Column<int>(type: "int", nullable: true),
                    FirstSeen = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastSeen = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    TicketId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    IsRealScan = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Findings", x => x.Id);
                    table.CheckConstraint("CK_Findings_ClosedAt", "([Status] = 5 AND [ClosedAt] IS NOT NULL) OR ([Status] <> 5 AND [ClosedAt] IS NULL)");
                    table.CheckConstraint("CK_Findings_Cvss", "[CvssScore] BETWEEN 0.0 AND 10.0");
                    table.CheckConstraint("CK_Findings_Priority", "[Priority] BETWEEN 0 AND 4");
                    table.CheckConstraint("CK_Findings_PriorityScore", "[PriorityScore] BETWEEN 0.0 AND 100.0");
                    table.CheckConstraint("CK_Findings_Severity", "[Severity] BETWEEN 0 AND 4");
                    table.CheckConstraint("CK_Findings_Status", "[Status] BETWEEN 0 AND 5");
                    table.ForeignKey(
                        name: "FK_Findings_Applications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalTable: "Applications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Findings_Teams_AssignedTeamId",
                        column: x => x.AssignedTeamId,
                        principalTable: "Teams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FindingSources",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FindingId = table.Column<int>(type: "int", nullable: false),
                    ScannerId = table.Column<int>(type: "int", nullable: false),
                    RuleId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Location = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    FirstReported = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastReported = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FindingSources", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FindingSources_Findings_FindingId",
                        column: x => x.FindingId,
                        principalTable: "Findings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FindingSources_Scanners_ScannerId",
                        column: x => x.ScannerId,
                        principalTable: "Scanners",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FindingStatusHistory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FindingId = table.Column<int>(type: "int", nullable: false),
                    FromStatus = table.Column<int>(type: "int", nullable: true),
                    ToStatus = table.Column<int>(type: "int", nullable: false),
                    Actor = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FindingStatusHistory", x => x.Id);
                    table.CheckConstraint("CK_History_From", "[FromStatus] IS NULL OR [FromStatus] BETWEEN 0 AND 5");
                    table.CheckConstraint("CK_History_To", "[ToStatus] BETWEEN 0 AND 5");
                    table.ForeignKey(
                        name: "FK_FindingStatusHistory_Findings_FindingId",
                        column: x => x.FindingId,
                        principalTable: "Findings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Applications_Name",
                table: "Applications",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Applications_OwningTeamId",
                table: "Applications",
                column: "OwningTeamId");

            migrationBuilder.CreateIndex(
                name: "IX_Findings_ApplicationId_Fingerprint",
                table: "Findings",
                columns: new[] { "ApplicationId", "Fingerprint" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Findings_AssignedTeamId",
                table: "Findings",
                column: "AssignedTeamId");

            migrationBuilder.CreateIndex(
                name: "IX_Findings_Status_PriorityScore",
                table: "Findings",
                columns: new[] { "Status", "PriorityScore" })
                .Annotation("SqlServer:Include", new[] { "Title", "ApplicationId", "Severity", "Priority", "CvssScore", "FirstSeen" });

            migrationBuilder.CreateIndex(
                name: "IX_FindingSources_FindingId",
                table: "FindingSources",
                column: "FindingId");

            migrationBuilder.CreateIndex(
                name: "IX_FindingSources_ScannerId_FindingId",
                table: "FindingSources",
                columns: new[] { "ScannerId", "FindingId" });

            migrationBuilder.CreateIndex(
                name: "IX_FindingStatusHistory_FindingId_At",
                table: "FindingStatusHistory",
                columns: new[] { "FindingId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_Scanners_Name",
                table: "Scanners",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Teams_Name",
                table: "Teams",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FindingSources");

            migrationBuilder.DropTable(
                name: "FindingStatusHistory");

            migrationBuilder.DropTable(
                name: "Scanners");

            migrationBuilder.DropTable(
                name: "Findings");

            migrationBuilder.DropTable(
                name: "Applications");

            migrationBuilder.DropTable(
                name: "Teams");
        }
    }
}
