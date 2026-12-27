using Identidade.Dominio;
using Identidade.Infraestrutura.Persistencia.Entidades;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Identidade.Infraestrutura.Persistencia;

public sealed class ContextoIdentidade : DbContext, IDataProtectionKeyContext
{
    public ContextoIdentidade(DbContextOptions<ContextoIdentidade> opcoes)
        : base(opcoes)
    {
    }

    public DbSet<ContaIdentidade> Identidades => Set<ContaIdentidade>();

    public DbSet<RegistroIdempotenciaCadastro> RegistrosIdempotenciaCadastro => Set<RegistroIdempotenciaCadastro>();

    public DbSet<ChaveIdempotenciaAtiva> ChavesIdempotenciaAtivas => Set<ChaveIdempotenciaAtiva>();

    public DbSet<EventoCaixaSaida> EventosCaixaSaida => Set<EventoCaixaSaida>();

    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

    public DbSet<RegistroTokenRenovacao> TokensRenovacao => Set<RegistroTokenRenovacao>();

    public DbSet<ContadorLimiteRequisicoes> ContadoresLimiteRequisicoes => Set<ContadorLimiteRequisicoes>();

    protected override void OnModelCreating(ModelBuilder construtorModelo)
    {
        construtorModelo.ApplyConfigurationsFromAssembly(typeof(ContextoIdentidade).Assembly);
        base.OnModelCreating(construtorModelo);
    }
}
