using Identidade.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identidade.Infraestrutura.Persistencia.Configuracoes;

public sealed class ConfiguracaoContaIdentidade : IEntityTypeConfiguration<ContaIdentidade>
{
    public void Configure(EntityTypeBuilder<ContaIdentidade> construtor)
    {
        construtor.ToTable("Identidades");
        construtor.HasKey(identidade => identidade.Identificador)
            .HasName("PK_Identidades");

        construtor.Property(identidade => identidade.Identificador)
            .HasColumnName("Identificador")
            .HasColumnType("char(36)")
            .ValueGeneratedNever();

        construtor.Property(identidade => identidade.IdentificadorAcesso)
            .HasColumnName("IdentificadorAcesso")
            .HasMaxLength(256)
            .UseCollation("utf8mb4_0900_as_ci")
            .IsRequired();

        construtor.HasIndex(identidade => identidade.IdentificadorAcesso)
            .IsUnique()
            .HasDatabaseName("UX_Identidades_IdentificadorAcesso");

        construtor.Property(identidade => identidade.HashSenha)
            .HasColumnName("HashSenha")
            .HasMaxLength(512)
            .IsRequired();

        construtor.Property(identidade => identidade.Situacao)
            .HasColumnName("Situacao")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
    }
}
