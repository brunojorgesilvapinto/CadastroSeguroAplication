using Identidade.Infraestrutura.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identidade.Infraestrutura.Persistencia.Configuracoes;

public sealed class ConfiguracaoContadorLimiteRequisicoes : IEntityTypeConfiguration<ContadorLimiteRequisicoes>
{
    public void Configure(EntityTypeBuilder<ContadorLimiteRequisicoes> construtor)
    {
        construtor.ToTable("ContadoresLimiteRequisicoes");
        construtor.HasKey(contador => contador.IdentificadorParticao)
            .HasName("PK_ContadoresLimiteRequisicoes");
        construtor.Property(contador => contador.IdentificadorParticao)
            .HasMaxLength(64)
            .UseCollation("utf8mb4_bin")
            .IsRequired();
        construtor.Property(contador => contador.InicioJanelaUtc)
            .HasColumnType("datetime(6)")
            .IsRequired();
        construtor.Property(contador => contador.FimJanelaUtc)
            .HasColumnType("datetime(6)")
            .IsRequired();
        construtor.Property(contador => contador.ExpiraEmUtc)
            .HasColumnType("datetime(6)")
            .IsRequired();
        construtor.Property(contador => contador.Quantidade)
            .IsRequired();
        construtor.HasIndex(contador => contador.ExpiraEmUtc)
            .HasDatabaseName("IX_ContadoresLimiteRequisicoes_Expiracao");
    }
}
