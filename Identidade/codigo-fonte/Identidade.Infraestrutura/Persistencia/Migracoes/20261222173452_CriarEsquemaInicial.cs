using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identidade.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class CriarEsquemaInicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder construtorMigracao)
        {
            construtorMigracao.AlterDatabase()
                .Annotation("MySQL:Charset", "utf8mb4");

            construtorMigracao.CreateTable(
                name: "Identidades",
                columns: colunas => new
                {
                    Identificador = colunas.Column<Guid>(type: "char(36)", nullable: false),
                    IdentificadorAcesso = colunas.Column<string>(type: "varchar(256)", maxLength: 256, nullable: false, collation: "utf8mb4_0900_as_ci"),
                    HashSenha = colunas.Column<string>(type: "varchar(512)", maxLength: 512, nullable: false),
                    Situacao = colunas.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false)
                },
                constraints: colunas =>
                {
                    colunas.PrimaryKey("PK_Identidades", item => item.Identificador);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            construtorMigracao.CreateTable(
                name: "EventosCaixaSaida",
                columns: colunas => new
                {
                    IdentificadorOperacao = colunas.Column<Guid>(type: "char(36)", nullable: false),
                    IdentificadorIdentidade = colunas.Column<Guid>(type: "char(36)", nullable: false),
                    Situacao = colunas.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    CriadoEmUtc = colunas.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ProximaTentativaEmUtc = colunas.Column<DateTime>(type: "datetime(6)", nullable: false),
                    QuantidadeTentativas = colunas.Column<int>(type: "int", nullable: false),
                    IdentificadorConcessao = colunas.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    ConcessaoExpiraEmUtc = colunas.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: colunas =>
                {
                    colunas.PrimaryKey("PK_EventosCaixaSaida", item => item.IdentificadorOperacao);
                    colunas.ForeignKey(
                        name: "FK_EventosCaixaSaida_Identidades",
                        column: item => item.IdentificadorIdentidade,
                        principalTable: "Identidades",
                        principalColumn: "Identificador",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            construtorMigracao.CreateTable(
                name: "RegistrosIdempotenciaCadastro",
                columns: colunas => new
                {
                    Identificador = colunas.Column<Guid>(type: "char(36)", nullable: false),
                    IdentificadorIdentidade = colunas.Column<Guid>(type: "char(36)", nullable: false),
                    HashChave = colunas.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_bin"),
                    ImpressaoDigitalSolicitacao = colunas.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    VerificadorSegredoConsulta = colunas.Column<string>(type: "varchar(512)", maxLength: 512, nullable: false),
                    SegredoConsultaProtegido = colunas.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: false),
                    CriadoEmUtc = colunas.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExpiraEmUtc = colunas.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: colunas =>
                {
                    colunas.PrimaryKey("PK_RegistrosIdempotenciaCadastro", item => item.Identificador);
                    colunas.ForeignKey(
                        name: "FK_RegistrosIdempotenciaCadastro_Identidades",
                        column: item => item.IdentificadorIdentidade,
                        principalTable: "Identidades",
                        principalColumn: "Identificador",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            construtorMigracao.CreateTable(
                name: "ChavesIdempotenciaAtivas",
                columns: colunas => new
                {
                    HashChave = colunas.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_bin"),
                    IdentificadorRegistro = colunas.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: colunas =>
                {
                    colunas.PrimaryKey("PK_ChavesIdempotenciaAtivas", item => item.HashChave);
                    colunas.ForeignKey(
                        name: "FK_ChavesIdempotenciaAtivas_Registro",
                        column: item => item.IdentificadorRegistro,
                        principalTable: "RegistrosIdempotenciaCadastro",
                        principalColumn: "Identificador",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            construtorMigracao.CreateIndex(
                name: "UX_ChavesIdempotenciaAtivas_Registro",
                table: "ChavesIdempotenciaAtivas",
                column: "IdentificadorRegistro",
                unique: true);

            construtorMigracao.CreateIndex(
                name: "IX_EventosCaixaSaida_Situacao_ProximaTentativa",
                table: "EventosCaixaSaida",
                columns: new[] { "Situacao", "ProximaTentativaEmUtc" });

            construtorMigracao.CreateIndex(
                name: "IX_EventosCaixaSaida_Identidade",
                table: "EventosCaixaSaida",
                column: "IdentificadorIdentidade");

            construtorMigracao.CreateIndex(
                name: "UX_Identidades_IdentificadorAcesso",
                table: "Identidades",
                column: "IdentificadorAcesso",
                unique: true);

            construtorMigracao.CreateIndex(
                name: "IX_RegistrosIdempotenciaCadastro_Chave_Criacao",
                table: "RegistrosIdempotenciaCadastro",
                columns: new[] { "HashChave", "CriadoEmUtc" });

            construtorMigracao.CreateIndex(
                name: "UX_RegistrosIdempotenciaCadastro_Identidade",
                table: "RegistrosIdempotenciaCadastro",
                column: "IdentificadorIdentidade",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder construtorMigracao)
        {
            construtorMigracao.DropTable(
                name: "ChavesIdempotenciaAtivas");

            construtorMigracao.DropTable(
                name: "EventosCaixaSaida");

            construtorMigracao.DropTable(
                name: "RegistrosIdempotenciaCadastro");

            construtorMigracao.DropTable(
                name: "Identidades");
        }
    }
}
