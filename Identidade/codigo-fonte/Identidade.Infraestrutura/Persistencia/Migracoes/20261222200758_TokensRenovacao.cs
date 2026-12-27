using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identidade.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class TokensRenovacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TokensRenovacao",
                columns: table => new
                {
                    Identificador = table.Column<Guid>(type: "char(36)", nullable: false),
                    IdentificadorIdentidade = table.Column<Guid>(type: "char(36)", nullable: false),
                    IdentificadorFamilia = table.Column<Guid>(type: "char(36)", nullable: false),
                    HashToken = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_bin"),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExpiraEmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    RevogadoEmUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    IdentificadorSubstituto = table.Column<Guid>(type: "char(36)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TokensRenovacao", x => x.Identificador);
                    table.ForeignKey(
                        name: "FK_TokensRenovacao_Identidades",
                        column: x => x.IdentificadorIdentidade,
                        principalTable: "Identidades",
                        principalColumn: "Identificador",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_TokensRenovacao_Familia",
                table: "TokensRenovacao",
                column: "IdentificadorFamilia");

            migrationBuilder.CreateIndex(
                name: "IX_TokensRenovacao_IdentificadorIdentidade",
                table: "TokensRenovacao",
                column: "IdentificadorIdentidade");

            migrationBuilder.CreateIndex(
                name: "UX_TokensRenovacao_Hash",
                table: "TokensRenovacao",
                column: "HashToken",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TokensRenovacao");
        }
    }
}
