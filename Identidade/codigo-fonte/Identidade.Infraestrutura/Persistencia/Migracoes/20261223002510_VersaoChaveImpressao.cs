using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identidade.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class VersaoChaveImpressao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "VersaoChaveImpressao",
                table: "RegistrosIdempotenciaCadastro",
                type: "varchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "v1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VersaoChaveImpressao",
                table: "RegistrosIdempotenciaCadastro");
        }
    }
}
