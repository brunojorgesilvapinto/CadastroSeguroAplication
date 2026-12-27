using Identidade.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identidade.Infraestrutura.Persistencia.Configuracoes;

public sealed class ConfiguracaoTokenRenovacao : IEntityTypeConfiguration<RegistroTokenRenovacao>
{
    public void Configure(EntityTypeBuilder<RegistroTokenRenovacao> construtor)
    {
        construtor.ToTable("TokensRenovacao");
        construtor.HasKey(token => token.Identificador)
            .HasName("PK_TokensRenovacao");

        construtor.Property(token => token.Identificador)
            .HasColumnType("char(36)")
            .ValueGeneratedNever();
        construtor.Property(token => token.IdentificadorIdentidade)
            .HasColumnType("char(36)")
            .IsRequired();
        construtor.Property(token => token.IdentificadorFamilia)
            .HasColumnType("char(36)")
            .IsRequired();
        construtor.Property(token => token.HashToken)
            .HasMaxLength(64)
            .UseCollation("utf8mb4_bin")
            .IsRequired();
        construtor.HasIndex(token => token.HashToken)
            .IsUnique()
            .HasDatabaseName("UX_TokensRenovacao_Hash");
        construtor.HasIndex(token => token.IdentificadorFamilia)
            .HasDatabaseName("IX_TokensRenovacao_Familia");
        construtor.Property(token => token.CriadoEmUtc)
            .HasColumnType("datetime(6)")
            .IsRequired();
        construtor.Property(token => token.ExpiraEmUtc)
            .HasColumnType("datetime(6)")
            .IsRequired();
        construtor.Property(token => token.RevogadoEmUtc)
            .HasColumnType("datetime(6)");
        construtor.Property(token => token.IdentificadorSubstituto)
            .HasColumnType("char(36)");

        construtor.HasOne<ContaIdentidade>()
            .WithMany()
            .HasForeignKey(token => token.IdentificadorIdentidade)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_TokensRenovacao_Identidades");
    }
}
