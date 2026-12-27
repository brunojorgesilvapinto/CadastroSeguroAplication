using Identidade.Dominio;
using Identidade.Aplicacao.Modelos;
using Identidade.Infraestrutura.Persistencia;
using Identidade.Infraestrutura.Persistencia.Repositorios;
using Microsoft.EntityFrameworkCore;

namespace Identidade.Infraestrutura.Testes;

[Collection(ColecaoTestesMysql.Nome)]
public sealed class TestesTokensRenovacaoIntegrado
{
    private readonly BancoMysqlDeTeste _banco;

    public TestesTokensRenovacaoIntegrado(BancoMysqlDeTeste banco)
    {
        _banco = banco;
    }

    [Fact]
    public async Task RotacaoPersisteSomenteHashEDetectaReutilizacaoRevogandoAFamilia()
    {
        var opcoes = await PrepararBanco();
        var identidade = await CriarIdentidadeAtiva(opcoes, "acesso-token-rotacao");
        var familia = Guid.NewGuid();
        var agora = DateTime.UtcNow;
        const string tokenInicial = "token-renovacao-inicial-de-teste";
        const string tokenNovo = "token-renovacao-rotacionado-de-teste";

        await using var contexto = new ContextoIdentidade(opcoes);
        var repositorio = new RepositorioTokensRenovacao(contexto);
        Assert.True(await repositorio.CriarAtomico(
            identidade.Identificador,
            familia,
            tokenInicial,
            agora,
            agora.AddDays(7),
            CancellationToken.None));

        var registroInicial = await repositorio.ObterPorToken(tokenInicial, CancellationToken.None);
        Assert.NotNull(registroInicial);
        var persistidoInicial = await contexto.TokensRenovacao.AsNoTracking().SingleAsync();
        Assert.NotEqual(tokenInicial, persistidoInicial.HashToken);
        Assert.Equal(64, persistidoInicial.HashToken.Length);

        Assert.Equal(
            ResultadoRotacaoToken.Rotacionado,
            await repositorio.RotacionarAtomico(
                tokenInicial,
                tokenNovo,
                agora.AddMinutes(1),
                agora.AddDays(7).AddMinutes(1),
                CancellationToken.None));

        var tokenAntigoDepoisDaRotacao = await repositorio.ObterPorToken(tokenInicial, CancellationToken.None);
        Assert.NotNull(tokenAntigoDepoisDaRotacao!.IdentificadorSubstituto);

        Assert.Equal(
            ResultadoRotacaoToken.ReutilizacaoDetectada,
            await repositorio.RotacionarAtomico(
                tokenInicial,
                "token-renovacao-nao-deve-ser-emitido",
                agora.AddMinutes(2),
                agora.AddDays(7).AddMinutes(2),
                CancellationToken.None));

        var tokenNovoRevogado = await repositorio.ObterPorToken(tokenNovo, CancellationToken.None);
        Assert.NotNull(tokenNovoRevogado?.RevogadoEmUtc);
        Assert.Equal(2, await contexto.TokensRenovacao.CountAsync());
    }

    [Fact]
    public async Task RotacoesConcorrentesDetectamReutilizacaoSemCriarFamiliasDuplicadas()
    {
        var opcoes = await PrepararBanco();
        var identidade = await CriarIdentidadeAtiva(opcoes, "acesso-token-concorrente");
        const string tokenInicial = "token-renovacao-concorrente";
        var familia = Guid.NewGuid();
        var agora = DateTime.UtcNow;

        await using var contextoInicial = new ContextoIdentidade(opcoes);
        var repositorioInicial = new RepositorioTokensRenovacao(contextoInicial);
        Assert.True(await repositorioInicial.CriarAtomico(
            identidade.Identificador,
            familia,
            tokenInicial,
            agora,
            agora.AddDays(7),
            CancellationToken.None));

        await using var contextoUm = new ContextoIdentidade(opcoes);
        await using var contextoDois = new ContextoIdentidade(opcoes);
        var repositorioUm = new RepositorioTokensRenovacao(contextoUm);
        var repositorioDois = new RepositorioTokensRenovacao(contextoDois);

        var resultados = await Task.WhenAll(
            repositorioUm.RotacionarAtomico(
                tokenInicial,
                "token-renovacao-concorrente-um",
                agora.AddMinutes(1),
                agora.AddDays(7).AddMinutes(1),
                CancellationToken.None),
            repositorioDois.RotacionarAtomico(
                tokenInicial,
                "token-renovacao-concorrente-dois",
                agora.AddMinutes(1),
                agora.AddDays(7).AddMinutes(1),
                CancellationToken.None));

        Assert.Single(resultados, resultado => resultado == ResultadoRotacaoToken.Rotacionado);
        Assert.Single(resultados, resultado => resultado == ResultadoRotacaoToken.ReutilizacaoDetectada);
        Assert.Equal(2, await contextoUm.TokensRenovacao.CountAsync());
        Assert.All(await contextoUm.TokensRenovacao.AsNoTracking().ToListAsync(),
            registro => Assert.NotNull(registro.RevogadoEmUtc));
    }

    private async Task<DbContextOptions<ContextoIdentidade>> PrepararBanco()
    {
        var opcoes = new DbContextOptionsBuilder<ContextoIdentidade>()
            .UseMySQL(_banco.CadeiaConexao)
            .Options;
        await using var contexto = new ContextoIdentidade(opcoes);
        await contexto.Database.EnsureDeletedAsync();
        await contexto.Database.MigrateAsync();
        return opcoes;
    }

    private static async Task<ContaIdentidade> CriarIdentidadeAtiva(
        DbContextOptions<ContextoIdentidade> opcoes,
        string identificadorAcesso)
    {
        var identidade = new ContaIdentidade(Guid.NewGuid(), identificadorAcesso, "hash-de-teste");
        identidade.Ativar();
        await using var contexto = new ContextoIdentidade(opcoes);
        contexto.Identidades.Add(identidade);
        await contexto.SaveChangesAsync();
        return identidade;
    }
}
