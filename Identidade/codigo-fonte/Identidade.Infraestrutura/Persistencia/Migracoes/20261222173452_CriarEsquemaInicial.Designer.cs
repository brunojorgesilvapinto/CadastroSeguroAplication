// <gerado automaticamente />
using System;
using Identidade.Infraestrutura.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

#nullable disable

namespace Identidade.Infraestrutura.Persistencia.Migracoes
{
    [DbContext(typeof(ContextoIdentidade))]
    [Migration("20261222173452_CriarEsquemaInicial")]
    partial class CriarEsquemaInicial
    {
        /// <inheritdoc />
        protected override void BuildTargetModel(ModelBuilder construtorModelo)
        {
#pragma warning disable 612, 618
            construtorModelo
                .HasAnnotation("ProductVersion", "10.0.12")
                .HasAnnotation("Relational:MaxIdentifierLength", 64);

            construtorModelo.Entity("Identidade.Dominio.ContaIdentidade", entidade =>
                {
                    entidade.Property<Guid>("Identificador")
                        .HasColumnType("char(36)")
                        .HasColumnName("Identificador");

                    entidade.Property<string>("HashSenha")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("varchar(512)")
                        .HasColumnName("HashSenha");

                    entidade.Property<string>("IdentificadorAcesso")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("varchar(256)")
                        .HasColumnName("IdentificadorAcesso")
                        .UseCollation("utf8mb4_0900_as_ci");

                    entidade.Property<string>("Situacao")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("varchar(32)")
                        .HasColumnName("Situacao");

                    entidade.HasKey("Identificador")
                        .HasName("PK_Identidades");

                    entidade.HasIndex("IdentificadorAcesso")
                        .IsUnique()
                        .HasDatabaseName("UX_Identidades_IdentificadorAcesso");

                    entidade.ToTable("Identidades", (string)null);
                });

            construtorModelo.Entity("Identidade.Infraestrutura.Persistencia.Entidades.ChaveIdempotenciaAtiva", entidade =>
                {
                    entidade.Property<string>("HashChave")
                        .HasMaxLength(64)
                        .HasColumnType("varchar(64)")
                        .UseCollation("utf8mb4_bin");

                    entidade.Property<Guid>("IdentificadorRegistro")
                        .HasColumnType("char(36)");

                    entidade.HasKey("HashChave")
                        .HasName("PK_ChavesIdempotenciaAtivas");

                    entidade.HasIndex("IdentificadorRegistro")
                        .IsUnique()
                        .HasDatabaseName("UX_ChavesIdempotenciaAtivas_Registro");

                    entidade.ToTable("ChavesIdempotenciaAtivas", (string)null);
                });

            construtorModelo.Entity("Identidade.Infraestrutura.Persistencia.Entidades.EventoCaixaSaida", entidade =>
                {
                    entidade.Property<Guid>("IdentificadorOperacao")
                        .HasColumnType("char(36)");

                    entidade.Property<DateTime?>("ConcessaoExpiraEmUtc")
                        .HasColumnType("datetime(6)");

                    entidade.Property<DateTime>("CriadoEmUtc")
                        .HasColumnType("datetime(6)");

                    entidade.Property<string>("IdentificadorConcessao")
                        .HasMaxLength(128)
                        .HasColumnType("varchar(128)");

                    entidade.Property<Guid>("IdentificadorIdentidade")
                        .HasColumnType("char(36)");

                    entidade.Property<DateTime>("ProximaTentativaEmUtc")
                        .HasColumnType("datetime(6)");

                    entidade.Property<int>("QuantidadeTentativas")
                        .HasColumnType("int");

                    entidade.Property<string>("Situacao")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("varchar(32)");

                    entidade.HasKey("IdentificadorOperacao")
                        .HasName("PK_EventosCaixaSaida");

                    entidade.HasIndex("IdentificadorIdentidade")
                        .HasDatabaseName("IX_EventosCaixaSaida_Identidade");

                    entidade.HasIndex("Situacao", "ProximaTentativaEmUtc")
                        .HasDatabaseName("IX_EventosCaixaSaida_Situacao_ProximaTentativa");

                    entidade.ToTable("EventosCaixaSaida", (string)null);
                });

            construtorModelo.Entity("Identidade.Infraestrutura.Persistencia.Entidades.RegistroIdempotenciaCadastro", entidade =>
                {
                    entidade.Property<Guid>("Identificador")
                        .HasColumnType("char(36)");

                    entidade.Property<DateTime>("CriadoEmUtc")
                        .HasColumnType("datetime(6)");

                    entidade.Property<DateTime>("ExpiraEmUtc")
                        .HasColumnType("datetime(6)");

                    entidade.Property<string>("HashChave")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("varchar(64)")
                        .UseCollation("utf8mb4_bin");

                    entidade.Property<Guid>("IdentificadorIdentidade")
                        .HasColumnType("char(36)");

                    entidade.Property<string>("ImpressaoDigitalSolicitacao")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("varchar(128)");

                    entidade.Property<string>("SegredoConsultaProtegido")
                        .IsRequired()
                        .HasMaxLength(2048)
                        .HasColumnType("varchar(2048)");

                    entidade.Property<string>("VerificadorSegredoConsulta")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("varchar(512)");

                    entidade.HasKey("Identificador")
                        .HasName("PK_RegistrosIdempotenciaCadastro");

                    entidade.HasIndex("IdentificadorIdentidade")
                        .IsUnique()
                        .HasDatabaseName("UX_RegistrosIdempotenciaCadastro_Identidade");

                    entidade.HasIndex("HashChave", "CriadoEmUtc")
                        .HasDatabaseName("IX_RegistrosIdempotenciaCadastro_Chave_Criacao");

                    entidade.ToTable("RegistrosIdempotenciaCadastro", (string)null);
                });

            construtorModelo.Entity("Identidade.Infraestrutura.Persistencia.Entidades.ChaveIdempotenciaAtiva", entidade =>
                {
                    entidade.HasOne("Identidade.Infraestrutura.Persistencia.Entidades.RegistroIdempotenciaCadastro", "Registro")
                        .WithOne()
                        .HasForeignKey("Identidade.Infraestrutura.Persistencia.Entidades.ChaveIdempotenciaAtiva", "IdentificadorRegistro")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_ChavesIdempotenciaAtivas_Registro");

                    entidade.Navigation("Registro");
                });

            construtorModelo.Entity("Identidade.Infraestrutura.Persistencia.Entidades.EventoCaixaSaida", entidade =>
                {
                    entidade.HasOne("Identidade.Dominio.ContaIdentidade", "Identidade")
                        .WithMany()
                        .HasForeignKey("Identidade.Infraestrutura.Persistencia.Entidades.EventoCaixaSaida", "IdentificadorIdentidade")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_EventosCaixaSaida_Identidades");

                    entidade.Navigation("Identidade");
                });

            construtorModelo.Entity("Identidade.Infraestrutura.Persistencia.Entidades.RegistroIdempotenciaCadastro", entidade =>
                {
                    entidade.HasOne("Identidade.Dominio.ContaIdentidade", "Identidade")
                        .WithOne()
                        .HasForeignKey("Identidade.Infraestrutura.Persistencia.Entidades.RegistroIdempotenciaCadastro", "IdentificadorIdentidade")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_RegistrosIdempotenciaCadastro_Identidades");

                    entidade.Navigation("Identidade");
                });
#pragma warning restore 612, 618
        }
    }
}
