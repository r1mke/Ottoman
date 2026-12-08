using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ottoman.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DeliveryCities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DeliveryCityId",
                table: "Orders",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Cities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cities", x => x.Id);
                });

            // The list starts with the larger towns; whatever clients had typed on earlier orders joins it, and those
            // orders are pointed at their city before the text column goes.
            migrationBuilder.Sql("""
                INSERT INTO Cities (Name)
                VALUES (N'Sarajevo'), (N'Mostar'), (N'Banja Luka'), (N'Tuzla'), (N'Zenica'), (N'Bihać'), (N'Brčko'),
                       (N'Trebinje'), (N'Konjic'), (N'Travnik'), (N'Bugojno'), (N'Goražde'), (N'Cazin'), (N'Visoko'),
                       (N'Livno'), (N'Prijedor'), (N'Doboj'), (N'Bijeljina'), (N'Široki Brijeg'), (N'Čapljina');
                """);
            migrationBuilder.Sql("""
                INSERT INTO Cities (Name)
                SELECT DISTINCT LEFT(LTRIM(RTRIM(o.DeliveryCity)), 100) FROM Orders o
                WHERE LTRIM(RTRIM(ISNULL(o.DeliveryCity, N''))) <> N''
                  AND NOT EXISTS (SELECT 1 FROM Cities c WHERE c.Name = LEFT(LTRIM(RTRIM(o.DeliveryCity)), 100));
                """);
            migrationBuilder.Sql("""
                UPDATE o SET o.DeliveryCityId = c.Id
                FROM Orders o JOIN Cities c ON c.Name = LEFT(LTRIM(RTRIM(o.DeliveryCity)), 100);
                """);

            migrationBuilder.DropColumn(
                name: "DeliveryCity",
                table: "Orders");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_DeliveryCityId",
                table: "Orders",
                column: "DeliveryCityId");

            migrationBuilder.CreateIndex(
                name: "IX_Cities_Name",
                table: "Cities",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Cities_DeliveryCityId",
                table: "Orders",
                column: "DeliveryCityId",
                principalTable: "Cities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Cities_DeliveryCityId",
                table: "Orders");

            migrationBuilder.DropTable(
                name: "Cities");

            migrationBuilder.DropIndex(
                name: "IX_Orders_DeliveryCityId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryCityId",
                table: "Orders");

            migrationBuilder.AddColumn<string>(
                name: "DeliveryCity",
                table: "Orders",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);
        }
    }
}
