using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identidade.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class LimitesRequisicoesDistribuidos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContadoresLimiteRequisicoes",
                columns: table => new
                {
                    IdentificadorParticao = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_bin"),
                    InicioJanelaUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    FimJanelaUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExpiraEmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Quantidade = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContadoresLimiteRequisicoes", x => x.IdentificadorParticao);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ContadoresLimiteRequisicoes_Expiracao",
                table: "ContadoresLimiteRequisicoes",
                column: "ExpiraEmUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContadoresLimiteRequisicoes");
        }
    }
}
