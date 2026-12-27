using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Usuarios.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class CriarEsquemaInicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PerfisUsuarios",
                columns: table => new
                {
                    IdentidadeId = table.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PerfisUsuarios", x => x.IdentidadeId);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "OperacoesIdempotencia",
                columns: table => new
                {
                    IdentificadorOperacao = table.Column<Guid>(type: "char(36)", nullable: false),
                    IdentidadeId = table.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperacoesIdempotencia", x => x.IdentificadorOperacao);
                    table.ForeignKey(
                        name: "FK_OperacoesIdempotencia_PerfisUsuarios_IdentidadeId",
                        column: x => x.IdentidadeId,
                        principalTable: "PerfisUsuarios",
                        principalColumn: "IdentidadeId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_OperacoesIdempotencia_IdentidadeId",
                table: "OperacoesIdempotencia",
                column: "IdentidadeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OperacoesIdempotencia");

            migrationBuilder.DropTable(
                name: "PerfisUsuarios");
        }
    }
}
