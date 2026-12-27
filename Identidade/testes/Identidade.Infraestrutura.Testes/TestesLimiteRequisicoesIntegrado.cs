using System.Security.Cryptography;
using System.Text;
using Identidade.Infraestrutura.Persistencia;
using Identidade.Infraestrutura.Persistencia.Repositorios;
using Microsoft.EntityFrameworkCore;

namespace Identidade.Infraestrutura.Testes;

[Collection(ColecaoTestesMysql.Nome)]
public sealed class TestesLimiteRequisicoesIntegrado
{
    private readonly BancoMysqlDeTeste _banco;

    public TestesLimiteRequisicoesIntegrado(BancoMysqlDeTeste banco)
    {
        _banco = banco;
    }

    [Fact]
    public async Task ContadorMySqlCompartilhadoAplicaLimiteSobConcorrenciaEReiniciaNaJanelaSeguinte()
    {
        var opcoes = new DbContextOptionsBuilder<ContextoIdentidade>()
            .UseMySQL(_banco.CadeiaConexao)
            .Options;
        await using (var contexto = new ContextoIdentidade(opcoes))
        {
            await contexto.Database.EnsureDeletedAsync();
            await contexto.Database.MigrateAsync();
        }

        var instante = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60 * 60);
        var inicioJanela = instante.UtcDateTime;
        var fimJanela = instante.AddMinutes(1).UtcDateTime;
        var particao = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("politica|ip-cliente-teste")));

        var resultados = await Task.WhenAll(Enumerable.Range(0, 10).Select(async _ =>
        {
            await using var contexto = new ContextoIdentidade(opcoes);
            var repositorio = new RepositorioLimiteRequisicoes(contexto);
            return await repositorio.TentarConsumir(
                particao,
                inicioJanela,
                fimJanela,
                5,
                CancellationToken.None);
        }));

        Assert.Equal(5, resultados.Count(resultado => resultado is null));
        Assert.Equal(5, resultados.Count(resultado => resultado is not null));

        await using (var contextoVerificacao = new ContextoIdentidade(opcoes))
        {
            var contador = await contextoVerificacao.ContadoresLimiteRequisicoes
                .AsNoTracking()
                .SingleAsync();
            Assert.Equal(5, contador.Quantidade);
            Assert.Equal(particao, contador.IdentificadorParticao);
        }

        await using (var contextoJanelaSeguinte = new ContextoIdentidade(opcoes))
        {
            var repositorio = new RepositorioLimiteRequisicoes(contextoJanelaSeguinte);
            var autorizado = await repositorio.TentarConsumir(
                particao,
                fimJanela,
                fimJanela.AddMinutes(1),
                5,
                CancellationToken.None);
            Assert.Null(autorizado);
            Assert.Equal(1, await contextoJanelaSeguinte.ContadoresLimiteRequisicoes
                .AsNoTracking()
                .Select(contador => contador.Quantidade)
                .SingleAsync());
        }
    }
}
