using Identidade.Infraestrutura.Persistencia;
using Identidade.Infraestrutura.Persistencia.Repositorios;
using Microsoft.EntityFrameworkCore;
using Identidade.Aplicacao.Contratos;

namespace Identidade.Infraestrutura.Testes;

[Collection(ColecaoTestesMysql.Nome)]
public sealed class TestesDisponibilidadeBancoIntegrado
{
    private readonly BancoMysqlDeTeste _banco;

    public TestesDisponibilidadeBancoIntegrado(BancoMysqlDeTeste banco)
    {
        _banco = banco;
    }

    [Fact]
    public async Task RepositoryDiferenciaBancoIndisponivelSchemaPendenteESchemaMigrado()
    {
        var opcoesBanco = new DbContextOptionsBuilder<ContextoIdentidade>()
            .UseMySQL(_banco.CadeiaConexao)
            .Options;
        await using var contexto = new ContextoIdentidade(opcoesBanco);
        await contexto.Database.EnsureDeletedAsync();
        var repositorio = new RepositorioIdentidade(contexto);
        await contexto.Database.EnsureCreatedAsync();
        Assert.False(await repositorio.BancoEEsquemaDisponiveis(CancellationToken.None));

        await contexto.Database.EnsureDeletedAsync();
        var opcoesBancoIndisponivel = new DbContextOptionsBuilder<ContextoIdentidade>()
            .UseMySQL("Server=127.0.0.1;Port=1;Database=identidade_teste;Connection Timeout=1;")
            .Options;
        await using (var contextoIndisponivel = new ContextoIdentidade(opcoesBancoIndisponivel))
        {
            var repositorioIndisponivel = new RepositorioIdentidade(contextoIndisponivel);
            Assert.False(await repositorioIndisponivel.BancoEEsquemaDisponiveis(CancellationToken.None));
        }

        await contexto.Database.MigrateAsync();
        Assert.True(await repositorio.BancoEEsquemaDisponiveis(CancellationToken.None));
    }
}
