using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ottoman.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ServiceIncludes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ServiceIncludes",
                columns: table => new
                {
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    IncludedServiceId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceIncludes", x => new { x.ServiceId, x.IncludedServiceId });
                    table.CheckConstraint("CK_ServiceInclude_NotSelf", "[ServiceId] <> [IncludedServiceId]");
                    table.ForeignKey(
                        name: "FK_ServiceIncludes_Services_IncludedServiceId",
                        column: x => x.IncludedServiceId,
                        principalTable: "Services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceIncludes_Services_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "Services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceIncludes_IncludedServiceId",
                table: "ServiceIncludes",
                column: "IncludedServiceId");

            // The combination that ships with the demo data: it already contains a haircut and a beard trim.
            migrationBuilder.Sql(@"
INSERT INTO ServiceIncludes (ServiceId, IncludedServiceId)
SELECT c.Id, i.Id FROM Services c JOIN Services i ON i.Name IN (N'Šišanje', N'Uređivanje brade')
WHERE c.Name = N'Šišanje & brada'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ServiceIncludes");
        }
    }
}
