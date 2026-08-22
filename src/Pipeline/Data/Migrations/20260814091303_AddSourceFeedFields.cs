using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pipeline.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSourceFeedFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "crawl_delay_seconds",
                table: "sources",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rss_feed_url",
                table: "sources",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "telegram_channel",
                table: "sources",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "crawl_delay_seconds",
                table: "sources");

            migrationBuilder.DropColumn(
                name: "rss_feed_url",
                table: "sources");

            migrationBuilder.DropColumn(
                name: "telegram_channel",
                table: "sources");
        }
    }
}
