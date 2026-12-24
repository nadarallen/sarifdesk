using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SarifDesk.Data.Migrations
{
    /// <inheritdoc />
    public partial class _0002_AllowReingestOfOlderUploads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_runs_project_id_content_sha256_run_index",
                table: "runs");

            migrationBuilder.CreateIndex(
                name: "IX_runs_project_id_content_sha256_run_index",
                table: "runs",
                columns: new[] { "project_id", "content_sha256", "run_index" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_runs_project_id_content_sha256_run_index",
                table: "runs");

            migrationBuilder.CreateIndex(
                name: "IX_runs_project_id_content_sha256_run_index",
                table: "runs",
                columns: new[] { "project_id", "content_sha256", "run_index" },
                unique: true);
        }
    }
}
