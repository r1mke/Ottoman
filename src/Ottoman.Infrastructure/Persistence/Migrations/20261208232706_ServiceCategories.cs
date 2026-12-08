using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ottoman.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ServiceCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ServiceCategories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ServiceCategoryLinks",
                columns: table => new
                {
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    CategoryId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceCategoryLinks", x => new { x.ServiceId, x.CategoryId });
                    table.ForeignKey(
                        name: "FK_ServiceCategoryLinks_ServiceCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "ServiceCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceCategoryLinks_Services_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "Services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceCategories_Name",
                table: "ServiceCategories",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceCategoryLinks_CategoryId",
                table: "ServiceCategoryLinks",
                column: "CategoryId");

            // A database that already has services gets categories for the demo ones by name; a service the admin added
            // as a combination takes the categories of what it contained. A fresh database is filled by the seeder.
            migrationBuilder.Sql("""
                DECLARE @map TABLE (Service nvarchar(200), Category nvarchar(100));
                INSERT INTO @map VALUES
                    (N'Šišanje', N'Šišanje'), (N'Srednja / duga kosa', N'Šišanje'),
                    (N'Šišanje & brada', N'Šišanje'), (N'Šišanje & brada', N'Brada'),
                    (N'Uređivanje brade', N'Brada'), (N'Masaža glave', N'Masaža');

                INSERT INTO ServiceCategories (Name)
                SELECT DISTINCT m.Category FROM @map m JOIN Services s ON s.Name = m.Service;

                INSERT INTO ServiceCategoryLinks (ServiceId, CategoryId)
                SELECT s.Id, c.Id FROM @map m
                JOIN Services s ON s.Name = m.Service
                JOIN ServiceCategories c ON c.Name = m.Category;

                INSERT INTO ServiceCategoryLinks (ServiceId, CategoryId)
                SELECT DISTINCT i.ServiceId, l.CategoryId FROM ServiceIncludes i
                JOIN ServiceCategoryLinks l ON l.ServiceId = i.IncludedServiceId
                WHERE NOT EXISTS (SELECT 1 FROM ServiceCategoryLinks x WHERE x.ServiceId = i.ServiceId);
                """);

            migrationBuilder.DropTable(
                name: "ServiceIncludes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ServiceCategoryLinks");

            migrationBuilder.DropTable(
                name: "ServiceCategories");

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
        }
    }
}
