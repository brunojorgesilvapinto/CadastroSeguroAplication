using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Usuarios.Aplicacao.Modelos;
using Usuarios.Dominio;
using Usuarios.Infraestrutura.Persistencia;
using Usuarios.Infraestrutura.Persistencia.Repositorios;

namespace Usuarios.Infraestrutura.Testes;

[Collection(ColecaoTestesMysqlUsuarios.Nome)]
public sealed class TestesRepositorioPerfisIntegrado
{
    private readonly BancoMysqlDeTeste _banco;

    public TestesRepositorioPerfisIntegrado(BancoMysqlDeTeste banco)
    {
        _banco = banco;
    }

    [Fact]
    public async Task CriacaoRepeticaoEConflitosMantemUnicidadePersistida()
    {
        await RecriarBancoAsync();
        var identidadeId = Guid.NewGuid();
        var identificadorOperacao = Guid.NewGuid();

        var primeiraCriacao = await CriarAsync(identidadeId, identificadorOperacao);
        var repeticao = await CriarAsync(identidadeId, identificadorOperacao);
        var chaveReutilizada = await CriarAsync(Guid.NewGuid(), identificadorOperacao);
        var identidadeExistente = await CriarAsync(identidadeId, Guid.NewGuid());

        Assert.Equal(ResultadoPersistenciaPerfil.Criado, primeiraCriacao);
        Assert.Equal(ResultadoPersistenciaPerfil.RepeticaoIdempotente, repeticao);
        Assert.Equal(ResultadoPersistenciaPerfil.Conflito, chaveReutilizada);
        Assert.Equal(ResultadoPersistenciaPerfil.Conflito, identidadeExistente);

        await using var contexto = CriarContexto();
        Assert.Equal(1, await contexto.Perfis.CountAsync());
        Assert.Equal(1, await ContarOperacoesAsync(contexto));
    }

    [Fact]
    public async Task DuasRequisicoesConcorrentesComMesmaChaveCriamUmPerfil()
    {
        await RecriarBancoAsync();
        var identidadeId = Guid.NewGuid();
        var identificadorOperacao = Guid.NewGuid();

        var resultados = await Task.WhenAll(
            CriarAsync(identidadeId, identificadorOperacao),
            CriarAsync(identidadeId, identificadorOperacao));

        Assert.Single(resultados, resultado => resultado == ResultadoPersistenciaPerfil.Criado);
        Assert.Single(resultados, resultado => resultado == ResultadoPersistenciaPerfil.RepeticaoIdempotente);

        await using var contexto = CriarContexto();
        Assert.Equal(1, await contexto.Perfis.CountAsync());
        Assert.Equal(1, await ContarOperacoesAsync(contexto));
    }

    [Fact]
    public async Task ChaveConcorrenteComConteudosDiferentesNaoDeixaPerfilOrfao()
    {
        await RecriarBancoAsync();
        var identificadorOperacao = Guid.NewGuid();

        var resultados = await Task.WhenAll(
            CriarAsync(Guid.NewGuid(), identificadorOperacao),
            CriarAsync(Guid.NewGuid(), identificadorOperacao));

        Assert.Single(resultados, resultado => resultado == ResultadoPersistenciaPerfil.Criado);
        Assert.Single(resultados, resultado => resultado == ResultadoPersistenciaPerfil.Conflito);

        await using var contexto = CriarContexto();
        Assert.Equal(1, await contexto.Perfis.CountAsync());
        Assert.Equal(1, await ContarOperacoesAsync(contexto));
    }

    [Fact]
    public async Task IdentidadeConcorrenteComChavesDiferentesCriaUmPerfil()
    {
        await RecriarBancoAsync();
        var identidadeId = Guid.NewGuid();

        var resultados = await Task.WhenAll(
            CriarAsync(identidadeId, Guid.NewGuid()),
            CriarAsync(identidadeId, Guid.NewGuid()));

        Assert.Single(resultados, resultado => resultado == ResultadoPersistenciaPerfil.Criado);
        Assert.Single(resultados, resultado => resultado == ResultadoPersistenciaPerfil.Conflito);

        await using var contexto = CriarContexto();
        Assert.Equal(1, await contexto.Perfis.CountAsync());
        Assert.Equal(1, await ContarOperacoesAsync(contexto));
    }

    [Fact]
    public async Task ProntidaoRejeitaTabelaRemovidaMesmoComHistoricoDeMigrationAplicado()
    {
        await RecriarBancoAsync();
        await using var contexto = CriarContexto();
        var repositorio = CriarRepositorio(contexto);

        Assert.True(await repositorio.BancoEEsquemaDisponiveisAsync(CancellationToken.None));
        await contexto.Database.ExecuteSqlRawAsync("DROP TABLE `OperacoesIdempotencia`");

        Assert.False(await repositorio.BancoEEsquemaDisponiveisAsync(CancellationToken.None));
    }

    private async Task RecriarBancoAsync()
    {
        await using var contexto = CriarContexto();
        await contexto.Database.EnsureDeletedAsync();
        await contexto.Database.MigrateAsync();
    }

    private async Task<ResultadoPersistenciaPerfil> CriarAsync(Guid identidadeId, Guid identificadorOperacao)
    {
        await using var contexto = CriarContexto();
        return await CriarRepositorio(contexto).CriarAtomicoAsync(
            PerfilUsuario.Criar(identidadeId),
            identificadorOperacao,
            CancellationToken.None);
    }

    private ContextoUsuarios CriarContexto()
    {
        var opcoes = new DbContextOptionsBuilder<ContextoUsuarios>()
            .UseMySQL(_banco.CadeiaConexao)
            .Options;
        return new ContextoUsuarios(opcoes);
    }

    private static RepositorioPerfis CriarRepositorio(ContextoUsuarios contexto) =>
        new(contexto, NullLogger<RepositorioPerfis>.Instance);

    private static async Task<int> ContarOperacoesAsync(ContextoUsuarios contexto) =>
        await contexto.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS `Value` FROM `OperacoesIdempotencia`")
            .SingleAsync();
}
