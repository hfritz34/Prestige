using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Prestige.Api.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class CatalogAccountDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_UserIdentity_User_UserId",
                table: "UserIdentity");

            migrationBuilder.AlterColumn<string>(
                name: "UserId",
                table: "UserIdentity",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddForeignKey(
                name: "FK_ImportHistories_User_UserId",
                table: "ImportHistories",
                column: "UserId",
                principalTable: "User",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_UserConsents_User_UserId",
                table: "UserConsents",
                column: "UserId",
                principalTable: "User",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_UserIdentity_User_UserId",
                table: "UserIdentity",
                column: "UserId",
                principalTable: "User",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Removing revocations would let a valid token provision a new account.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "UserIdentity" WHERE "UserId" IS NULL) THEN
                        RAISE EXCEPTION 'Cannot downgrade account deletion while revoked identities exist';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_ImportHistories_User_UserId",
                table: "ImportHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_UserConsents_User_UserId",
                table: "UserConsents");

            migrationBuilder.DropForeignKey(
                name: "FK_UserIdentity_User_UserId",
                table: "UserIdentity");

            migrationBuilder.AlterColumn<string>(
                name: "UserId",
                table: "UserIdentity",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_UserIdentity_User_UserId",
                table: "UserIdentity",
                column: "UserId",
                principalTable: "User",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
