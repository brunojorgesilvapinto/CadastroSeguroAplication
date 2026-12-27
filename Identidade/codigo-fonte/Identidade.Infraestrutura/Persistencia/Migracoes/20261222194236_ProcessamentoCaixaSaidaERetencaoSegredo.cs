using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identidade.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class ProcessamentoCaixaSaidaERetencaoSegredo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "SegredoConsultaProtegido",
                table: "RegistrosIdempotenciaCadastro",
                type: "varchar(2048)",
                maxLength: 2048,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(2048)",
                oldMaxLength: 2048);

            migrationBuilder.AddColumn<DateTime>(
                name: "FinalizadoEmUtc",
                table: "EventosCaixaSaida",
                type: "datetime(6)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FinalizadoEmUtc",
                table: "EventosCaixaSaida");

            migrationBuilder.AlterColumn<string>(
                name: "SegredoConsultaProtegido",
                table: "RegistrosIdempotenciaCadastro",
                type: "varchar(2048)",
                maxLength: 2048,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "varchar(2048)",
                oldMaxLength: 2048,
                oldNullable: true);
        }
    }
}
