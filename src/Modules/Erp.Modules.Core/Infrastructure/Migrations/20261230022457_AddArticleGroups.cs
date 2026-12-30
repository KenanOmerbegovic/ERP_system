using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.Core.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddArticleGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "article_group_id",
                schema: "core",
                table: "articles",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "article_groups",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_article_groups", x => x.id);
                    table.ForeignKey(
                        name: "fk_article_groups_companies_company_id",
                        column: x => x.company_id,
                        principalSchema: "core",
                        principalTable: "companies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Articles from before groups existed go into a default group of their company, which users can rename or empty.
            migrationBuilder.Sql(
                """
                INSERT INTO core.article_groups (id, code, name, is_active, company_id)
                SELECT gen_random_uuid(), 'OSTALO', 'Ostalo', TRUE, company_id
                FROM (SELECT DISTINCT company_id FROM core.articles) AS companies_with_articles;

                UPDATE core.articles
                SET article_group_id = article_groups.id
                FROM core.article_groups
                WHERE article_groups.company_id = articles.company_id;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "article_group_id",
                schema: "core",
                table: "articles",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_articles_article_group_id",
                schema: "core",
                table: "articles",
                column: "article_group_id");

            migrationBuilder.CreateIndex(
                name: "ix_article_groups_company_id_code",
                schema: "core",
                table: "article_groups",
                columns: new[] { "company_id", "code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_articles_article_groups_article_group_id",
                schema: "core",
                table: "articles",
                column: "article_group_id",
                principalSchema: "core",
                principalTable: "article_groups",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_articles_article_groups_article_group_id",
                schema: "core",
                table: "articles");

            migrationBuilder.DropTable(
                name: "article_groups",
                schema: "core");

            migrationBuilder.DropIndex(
                name: "ix_articles_article_group_id",
                schema: "core",
                table: "articles");

            migrationBuilder.DropColumn(
                name: "article_group_id",
                schema: "core",
                table: "articles");
        }
    }
}
