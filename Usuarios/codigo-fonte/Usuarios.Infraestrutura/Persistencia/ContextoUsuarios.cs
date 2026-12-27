using Microsoft.EntityFrameworkCore;
using Usuarios.Dominio;
using Usuarios.Infraestrutura.Persistencia.Entidades;

namespace Usuarios.Infraestrutura.Persistencia;

public sealed class ContextoUsuarios(DbContextOptions<ContextoUsuarios> opcoes) : DbContext(opcoes)
{
    public DbSet<PerfilUsuario> Perfis => Set<PerfilUsuario>();

    internal DbSet<OperacaoIdempotencia> OperacoesIdempotencia => Set<OperacaoIdempotencia>();

    protected override void OnModelCreating(ModelBuilder construtorModelo)
    {
        ArgumentNullException.ThrowIfNull(construtorModelo);

        construtorModelo.Entity<PerfilUsuario>(entidade =>
        {
            entidade.ToTable("PerfisUsuarios");
            entidade.HasKey(perfil => perfil.IdentidadeId);
            entidade.Property(perfil => perfil.IdentidadeId)
                .HasColumnType("char(36)")
                .IsRequired();
        });

        construtorModelo.Entity<OperacaoIdempotencia>(entidade =>
        {
            entidade.ToTable("OperacoesIdempotencia");
            entidade.HasKey(operacao => operacao.IdentificadorOperacao);
            entidade.Property(operacao => operacao.IdentificadorOperacao)
                .HasColumnType("char(36)")
                .IsRequired();
            entidade.Property(operacao => operacao.IdentidadeId)
                .HasColumnType("char(36)")
                .IsRequired();
            entidade.HasOne<PerfilUsuario>()
                .WithMany()
                .HasForeignKey(operacao => operacao.IdentidadeId)
                .HasConstraintName("FK_OperacoesIdempotencia_PerfisUsuarios_IdentidadeId")
                .OnDelete(DeleteBehavior.Restrict);
        });

        base.OnModelCreating(construtorModelo);
    }
}
