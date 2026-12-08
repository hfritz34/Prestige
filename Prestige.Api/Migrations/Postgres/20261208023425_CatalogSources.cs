using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Prestige.Api.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class CatalogSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CatalogSource",
                columns: table => new
                {
                    Provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ItemType = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    ExternalId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ItemId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    TrackId = table.Column<string>(type: "text", nullable: true),
                    AlbumId = table.Column<string>(type: "text", nullable: true),
                    ArtistId = table.Column<string>(type: "text", nullable: true),
                    SourceUrl = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    License = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ImportedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DiscNumber = table.Column<int>(type: "integer", nullable: true),
                    TrackNumber = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogSource", x => new { x.Provider, x.ItemType, x.ExternalId });
                    table.CheckConstraint("CK_CatalogSource_Item", "(\"ItemType\" = 'track' AND \"TrackId\" = \"ItemId\" AND \"TrackId\" IS NOT NULL AND \"AlbumId\" IS NULL AND \"ArtistId\" IS NULL) OR\n(\"ItemType\" = 'album' AND \"AlbumId\" = \"ItemId\" AND \"AlbumId\" IS NOT NULL AND \"TrackId\" IS NULL AND \"ArtistId\" IS NULL) OR\n(\"ItemType\" = 'artist' AND \"ArtistId\" = \"ItemId\" AND \"ArtistId\" IS NOT NULL AND \"TrackId\" IS NULL AND \"AlbumId\" IS NULL)");
                    table.CheckConstraint("CK_CatalogSource_Position", "(\"ItemType\" = 'track' AND \"DiscNumber\" IS NOT NULL AND \"DiscNumber\" > 0 AND \"TrackNumber\" IS NOT NULL AND \"TrackNumber\" > 0) OR\n(\"ItemType\" <> 'track' AND \"DiscNumber\" IS NULL AND \"TrackNumber\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_CatalogSource_Album_AlbumId",
                        column: x => x.AlbumId,
                        principalTable: "Album",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CatalogSource_Artist_ArtistId",
                        column: x => x.ArtistId,
                        principalTable: "Artist",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CatalogSource_Track_TrackId",
                        column: x => x.TrackId,
                        principalTable: "Track",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CatalogSource_AlbumId",
                table: "CatalogSource",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_CatalogSource_ArtistId",
                table: "CatalogSource",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_CatalogSource_Provider_ItemType_ItemId",
                table: "CatalogSource",
                columns: new[] { "Provider", "ItemType", "ItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CatalogSource_TrackId",
                table: "CatalogSource",
                column: "TrackId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CatalogSource");
        }
    }
}
