using Identidade.Infraestrutura.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identidade.Infraestrutura.Persistencia.Configuracoes;

public sealed class ConfiguracaoChaveIdempotenciaAtiva : IEntityTypeConfiguration<ChaveIdempotenciaAtiva>
{
    public void Configure(EntityTypeBuilder<ChaveIdempotenciaAtiva> construtor)
    {
        construtor.ToTable("ChavesIdempotenciaAtivas");
        construtor.HasKey(chave => chave.HashChave)
            .HasName("PK_ChavesIdempotenciaAtivas");
        construtor.Property(chave => chave.HashChave)
            .HasMaxLength(64)
            .UseCollation("utf8mb4_bin")
            .ValueGeneratedNever();
        construtor.Property(chave => chave.IdentificadorRegistro)
            .HasColumnType("char(36)")
            .IsRequired();
        construtor.HasIndex(chave => chave.IdentificadorRegistro)
            .IsUnique()
            .HasDatabaseName("UX_ChavesIdempotenciaAtivas_Registro");

        construtor.HasOne(chave => chave.Registro)
            .WithOne()
            .HasForeignKey<ChaveIdempotenciaAtiva>(chave => chave.IdentificadorRegistro)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ChavesIdempotenciaAtivas_Registro");
    }
}
