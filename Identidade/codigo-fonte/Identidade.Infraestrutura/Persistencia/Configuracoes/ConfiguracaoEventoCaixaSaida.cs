using Identidade.Infraestrutura.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identidade.Infraestrutura.Persistencia.Configuracoes;

public sealed class ConfiguracaoEventoCaixaSaida : IEntityTypeConfiguration<EventoCaixaSaida>
{
    public void Configure(EntityTypeBuilder<EventoCaixaSaida> construtor)
    {
        construtor.ToTable("EventosCaixaSaida");
        construtor.HasKey(evento => evento.IdentificadorOperacao)
            .HasName("PK_EventosCaixaSaida");
        construtor.Property(evento => evento.IdentificadorOperacao)
            .HasColumnType("char(36)")
            .ValueGeneratedNever();
        construtor.Property(evento => evento.IdentificadorIdentidade)
            .HasColumnType("char(36)")
            .IsRequired();
        construtor.HasIndex(evento => evento.IdentificadorIdentidade)
            .HasDatabaseName("IX_EventosCaixaSaida_Identidade");
        construtor.Property(evento => evento.Situacao)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        construtor.Property(evento => evento.CriadoEmUtc)
            .HasColumnType("datetime(6)")
            .IsRequired();
        construtor.Property(evento => evento.ProximaTentativaEmUtc)
            .HasColumnType("datetime(6)")
            .IsRequired();
        construtor.Property(evento => evento.QuantidadeTentativas)
            .IsRequired();
        construtor.Property(evento => evento.IdentificadorConcessao)
            .HasMaxLength(128);
        construtor.Property(evento => evento.ConcessaoExpiraEmUtc)
            .HasColumnType("datetime(6)");
        construtor.Property(evento => evento.FinalizadoEmUtc)
            .HasColumnType("datetime(6)");
        construtor.HasIndex(evento => new { evento.Situacao, evento.ProximaTentativaEmUtc })
            .HasDatabaseName("IX_EventosCaixaSaida_Situacao_ProximaTentativa");

        construtor.HasOne(evento => evento.Identidade)
            .WithMany()
            .HasForeignKey(evento => evento.IdentificadorIdentidade)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_EventosCaixaSaida_Identidades");
    }
}
