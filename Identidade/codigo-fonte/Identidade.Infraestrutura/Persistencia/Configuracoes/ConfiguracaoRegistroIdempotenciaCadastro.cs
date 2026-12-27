using Identidade.Infraestrutura.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identidade.Infraestrutura.Persistencia.Configuracoes;

public sealed class ConfiguracaoRegistroIdempotenciaCadastro : IEntityTypeConfiguration<RegistroIdempotenciaCadastro>
{
    public void Configure(EntityTypeBuilder<RegistroIdempotenciaCadastro> construtor)
    {
        construtor.ToTable("RegistrosIdempotenciaCadastro");
        construtor.HasKey(registro => registro.Identificador)
            .HasName("PK_RegistrosIdempotenciaCadastro");

        construtor.Property(registro => registro.Identificador)
            .HasColumnType("char(36)")
            .ValueGeneratedNever();
        construtor.Property(registro => registro.IdentificadorIdentidade)
            .HasColumnType("char(36)")
            .IsRequired();
        construtor.HasIndex(registro => registro.IdentificadorIdentidade)
            .IsUnique()
            .HasDatabaseName("UX_RegistrosIdempotenciaCadastro_Identidade");

        construtor.Property(registro => registro.HashChave)
            .HasMaxLength(64)
            .UseCollation("utf8mb4_bin")
            .IsRequired();
        construtor.HasIndex(registro => new { registro.HashChave, registro.CriadoEmUtc })
            .HasDatabaseName("IX_RegistrosIdempotenciaCadastro_Chave_Criacao");

        construtor.Property(registro => registro.ImpressaoDigitalSolicitacao)
            .HasMaxLength(128)
            .IsRequired();
        construtor.Property(registro => registro.VersaoChaveImpressao)
            .HasMaxLength(32)
            .IsRequired();
        construtor.Property(registro => registro.VerificadorSegredoConsulta)
            .HasMaxLength(512)
            .IsRequired();
        construtor.Property(registro => registro.SegredoConsultaProtegido)
            .HasMaxLength(2048)
            .IsRequired(false);
        construtor.Property(registro => registro.CriadoEmUtc)
            .HasColumnType("datetime(6)")
            .IsRequired();
        construtor.Property(registro => registro.ExpiraEmUtc)
            .HasColumnType("datetime(6)")
            .IsRequired();

        construtor.HasOne(registro => registro.Identidade)
            .WithOne()
            .HasForeignKey<RegistroIdempotenciaCadastro>(registro => registro.IdentificadorIdentidade)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_RegistrosIdempotenciaCadastro_Identidades");
    }
}
