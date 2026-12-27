using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;
using Identidade.Infraestrutura.Persistencia;
using Identidade.Infraestrutura.Persistencia.Entidades;
using Identidade.Infraestrutura.Persistencia.Repositorios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using MySql.Data.MySqlClient;

namespace Identidade.Infraestrutura.Testes;

[Collection(ColecaoTestesMysql.Nome)]
public sealed class TestesRepositorioIdentidade
{
    private readonly BancoMysqlDeTeste _banco;

    public TestesRepositorioIdentidade(BancoMysqlDeTeste banco)
    {
        _banco = banco;
    }

    [Fact]
    public async Task CadastroArmazenaIdentidadeIdempotenciaESaidaNaMesmaTransacao()
    {
        await using var contexto = await PrepararBanco();
        var cadastro = CriarCadastro();
        var repositorio = new RepositorioIdentidade(contexto);

        var salvo = await repositorio.TentarSalvarCadastroPendenteAtomico(cadastro, CancellationToken.None);

        Assert.Equal(ResultadoPersistenciaCadastro.Salvo, salvo);
        var identidade = await repositorio.ObterPorIdentificador(cadastro.Identidade.Identificador, CancellationToken.None);
        Assert.NotNull(identidade);
        Assert.Equal("ACESSO-TESTE", identidade.IdentificadorAcesso);
        Assert.Equal("hash-da-senha", identidade.HashSenha);
        Assert.Equal(SituacaoCadastro.Pendente, identidade.Situacao);

        var registro = await repositorio.ObterPorChaveIdempotencia(cadastro.ChaveIdempotencia, CancellationToken.None);
        Assert.NotNull(registro);
        Assert.Equal(cadastro.CriadoEmUtc.Ticks / 10, registro.CriadoEmUtc.Ticks / 10);
        Assert.Equal(cadastro.ExpiraEmUtc.Ticks / 10, registro.ExpiraEmUtc.Ticks / 10);
        Assert.Equal(cadastro.ImpressaoDigitalSolicitacao, registro.ImpressaoDigitalSolicitacao);
        Assert.Equal(cadastro.VersaoChaveImpressao, registro.VersaoChaveImpressao);
        Assert.Equal(cadastro.VerificadorSegredoConsulta, registro.VerificadorSegredoConsulta);
        Assert.Equal(cadastro.SegredoConsultaProtegido, registro.SegredoConsultaProtegido);
        var registroPersistido = await contexto.RegistrosIdempotenciaCadastro.AsNoTracking().SingleAsync();
        Assert.Equal(64, registroPersistido.HashChave.Length);
        Assert.NotEqual(cadastro.ChaveIdempotencia, registroPersistido.HashChave);

        var evento = await contexto.EventosCaixaSaida.AsNoTracking().SingleAsync();
        Assert.Equal(cadastro.EventoCriacaoPerfil.IdentificadorOperacao, evento.IdentificadorOperacao);
        Assert.Equal(cadastro.Identidade.Identificador, evento.IdentificadorIdentidade);
        Assert.Equal(SituacaoEventoCaixaSaida.Pendente, evento.Situacao);
        Assert.Equal(0, evento.QuantidadeTentativas);
        Assert.True(await repositorio.ExisteCadastroQueDependeDaVersaoImpressao(
            cadastro.VersaoChaveImpressao,
            DateTime.UtcNow,
            CancellationToken.None));
    }

    [Theory]
    [InlineData(SituacaoCadastro.Pendente)]
    [InlineData(SituacaoCadastro.Ativo)]
    [InlineData(SituacaoCadastro.RevisaoNecessaria)]
    public async Task PersistenciaPreservaTodosOsEstadosDaIdentidade(SituacaoCadastro situacao)
    {
        await using var contexto = await PrepararBanco();
        var cadastro = CriarCadastro();
        if (situacao == SituacaoCadastro.Ativo)
        {
            cadastro.Identidade.Ativar();
        }
        else if (situacao == SituacaoCadastro.RevisaoNecessaria)
        {
            cadastro.Identidade.MarcarParaRevisao();
        }

        var repositorio = new RepositorioIdentidade(contexto);
        Assert.Equal(ResultadoPersistenciaCadastro.Salvo,
            await repositorio.TentarSalvarCadastroPendenteAtomico(cadastro, CancellationToken.None));

        var persistida = await repositorio.ObterPorIdentificador(cadastro.Identidade.Identificador, CancellationToken.None);

        Assert.Equal(situacao, persistida!.Situacao);
    }

    [Fact]
    public async Task AtualizacaoDeSituacaoPersisteApenasAIdentidadeExistente()
    {
        await using var contexto = await PrepararBanco();
        var cadastro = CriarCadastro();
        var repositorio = new RepositorioIdentidade(contexto);
        Assert.Equal(ResultadoPersistenciaCadastro.Salvo,
            await repositorio.TentarSalvarCadastroPendenteAtomico(cadastro, CancellationToken.None));

        var identidade = await repositorio.ObterPorIdentificador(cadastro.Identidade.Identificador, CancellationToken.None);
        identidade!.Ativar();
        await repositorio.Salvar(identidade, CancellationToken.None);

        var persistida = await repositorio.ObterPorIdentificador(cadastro.Identidade.Identificador, CancellationToken.None);
        Assert.Equal(SituacaoCadastro.Ativo, persistida!.Situacao);
        Assert.Equal(1, await contexto.Identidades.CountAsync());
        Assert.Equal(1, await contexto.RegistrosIdempotenciaCadastro.CountAsync());
        Assert.Equal(1, await contexto.EventosCaixaSaida.CountAsync());
    }

    [Fact]
    public async Task AtualizacaoCondicionalDoHashNaoSobrescreveValorAlteradoConcorrentemente()
    {
        await using var contexto = await PrepararBanco();
        var cadastro = CriarCadastro();
        var repositorio = new RepositorioIdentidade(contexto);
        Assert.Equal(ResultadoPersistenciaCadastro.Salvo,
            await repositorio.TentarSalvarCadastroPendenteAtomico(cadastro, CancellationToken.None));

        var atualizado = await repositorio.AtualizarHashSenhaSeAtual(
            cadastro.Identidade.Identificador,
            "hash-da-senha",
            "hash-recalculado",
            CancellationToken.None);
        var sobrescrito = await repositorio.AtualizarHashSenhaSeAtual(
            cadastro.Identidade.Identificador,
            "hash-da-senha",
            "hash-obsoleto",
            CancellationToken.None);

        Assert.True(atualizado);
        Assert.False(sobrescrito);
        Assert.Equal("hash-recalculado", (await repositorio.ObterPorIdentificador(
            cadastro.Identidade.Identificador,
            CancellationToken.None))!.HashSenha);
    }

    [Fact]
    public async Task MigrationDeVersaoHmacAtribuiV1ARegistrosIdempotentesLegados()
    {
        var opcoes = new DbContextOptionsBuilder<ContextoIdentidade>()
            .UseMySQL(_banco.CadeiaConexao)
            .Options;
        var identificadorIdentidade = Guid.NewGuid();
        var identificadorRegistro = Guid.NewGuid();
        var agora = DateTime.UtcNow;

        await using (var contextoAntigo = new ContextoIdentidade(opcoes))
        {
            await contextoAntigo.Database.EnsureDeletedAsync();
            await contextoAntigo.Database.MigrateAsync("20261223001459_LimitesRequisicoesDistribuidos");
            contextoAntigo.Identidades.Add(new ContaIdentidade(
                identificadorIdentidade,
                "acesso-legado-hmac",
                "hash-legado"));
            await contextoAntigo.SaveChangesAsync();
            await contextoAntigo.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO `RegistrosIdempotenciaCadastro`
                    (`Identificador`, `IdentificadorIdentidade`, `HashChave`, `ImpressaoDigitalSolicitacao`,
                     `VerificadorSegredoConsulta`, `SegredoConsultaProtegido`, `CriadoEmUtc`, `ExpiraEmUtc`)
                VALUES
                    ({identificadorRegistro}, {identificadorIdentidade}, {new string('A', 64)},
                     {new string('B', 64)}, {new string('C', 64)}, {"segredo-legado-protegido"},
                     {agora}, {agora.AddHours(24)})
                """);
            await contextoAntigo.Database.MigrateAsync();
            contextoAntigo.ChangeTracker.Clear();

            var registroMigrado = await contextoAntigo.RegistrosIdempotenciaCadastro
                .AsNoTracking()
                .SingleAsync(registro => registro.Identificador == identificadorRegistro);

            Assert.Equal("v1", registroMigrado.VersaoChaveImpressao);
        }
    }

    [Fact]
    public async Task UnicidadeDoIdentificadorIgnoraDiferencaEntreMaiusculas()
    {
        await using var contexto = await PrepararBanco();
        var primeiro = CriarCadastro("primeira-chave", "identificador-único");
        var segundo = CriarCadastro("segunda-chave", "IDENTIFICADOR-ÚNICO");
        var repositorio = new RepositorioIdentidade(contexto);

        Assert.Equal(ResultadoPersistenciaCadastro.Salvo,
            await repositorio.TentarSalvarCadastroPendenteAtomico(primeiro, CancellationToken.None));
        Assert.Equal(ResultadoPersistenciaCadastro.IdentificadorAcessoEmUso,
            await repositorio.TentarSalvarCadastroPendenteAtomico(segundo, CancellationToken.None));

        Assert.Equal(1, await contexto.Identidades.CountAsync());
        Assert.Equal(1, await contexto.RegistrosIdempotenciaCadastro.CountAsync());
        Assert.Equal(1, await contexto.EventosCaixaSaida.CountAsync());
    }

    [Fact]
    public async Task IndiceDoMySqlRejeitaVariacaoDeMaiusculasMesmoForaDoDominio()
    {
        await using var contexto = await PrepararBanco();
        var cadastro = CriarCadastro("chave-case", "Acesso-Case");
        var repositorio = new RepositorioIdentidade(contexto);
        Assert.Equal(ResultadoPersistenciaCadastro.Salvo,
            await repositorio.TentarSalvarCadastroPendenteAtomico(cadastro, CancellationToken.None));
        var identificador = Guid.NewGuid();
        const string acesso = "ACESSO-CASE";
        const string hash = "hash-da-senha";
        const string situacao = "Pendente";

        await Assert.ThrowsAsync<MySqlException>(() => contexto.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO `Identidades` (`Identificador`, `IdentificadorAcesso`, `HashSenha`, `Situacao`) VALUES ({identificador}, {acesso}, {hash}, {situacao})"));
        Assert.Equal(1, await contexto.Identidades.CountAsync());
    }

    [Fact]
    public async Task ColisaoDeEventoDesfazIdentidadeIdempotenciaEChaveAtiva()
    {
        await using var contexto = await PrepararBanco();
        var identificadorOperacao = Guid.NewGuid();
        var primeiro = CriarCadastro("primeira-chave", "primeiro-acesso", identificadorOperacao);
        var segundo = CriarCadastro("segunda-chave", "segundo-acesso", identificadorOperacao);
        var repositorio = new RepositorioIdentidade(contexto);
        Assert.Equal(ResultadoPersistenciaCadastro.Salvo,
            await repositorio.TentarSalvarCadastroPendenteAtomico(primeiro, CancellationToken.None));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => repositorio.TentarSalvarCadastroPendenteAtomico(segundo, CancellationToken.None));

        Assert.Null(await repositorio.ObterPorIdentificador(segundo.Identidade.Identificador, CancellationToken.None));
        Assert.Null(await repositorio.ObterPorChaveIdempotencia(segundo.ChaveIdempotencia, CancellationToken.None));
        Assert.Equal(1, await contexto.Identidades.CountAsync());
        Assert.Equal(1, await contexto.RegistrosIdempotenciaCadastro.CountAsync());
        Assert.Equal(1, await contexto.ChavesIdempotenciaAtivas.CountAsync());
        Assert.Equal(1, await contexto.EventosCaixaSaida.CountAsync());
    }

    [Fact]
    public async Task RepeticaoConcorrenteDaMesmaChaveCriaApenasUmCadastro()
    {
        await using var contextoInicial = await PrepararBanco();
        var cadastroUm = CriarCadastro("chave-concorrente", "acesso-concorrente-um");
        var cadastroDois = CriarCadastro("chave-concorrente", "acesso-concorrente-dois");
        await using var contextoUm = CriarContexto();
        await using var contextoDois = CriarContexto();
        var repositorioUm = new RepositorioIdentidade(contextoUm);
        var repositorioDois = new RepositorioIdentidade(contextoDois);

        var resultados = await Task.WhenAll(
            repositorioUm.TentarSalvarCadastroPendenteAtomico(cadastroUm, CancellationToken.None),
            repositorioDois.TentarSalvarCadastroPendenteAtomico(cadastroDois, CancellationToken.None));

        Assert.Single(resultados, resultado => resultado == ResultadoPersistenciaCadastro.Salvo);
        Assert.Single(resultados, resultado => resultado == ResultadoPersistenciaCadastro.ChaveIdempotenciaEmUso);
        Assert.Equal(1, await contextoInicial.Identidades.CountAsync());
        Assert.Equal(1, await contextoInicial.RegistrosIdempotenciaCadastro.CountAsync());
        Assert.Equal(1, await contextoInicial.EventosCaixaSaida.CountAsync());
    }

    [Fact]
    public async Task ChaveExpiradaDeCadastroFinalizadoPodeSerReutilizadaSemApagarHistorico()
    {
        await using var contexto = await PrepararBanco();
        var cadastroAntigo = CriarCadastro("chave-reutilizavel", "acesso-antigo", expirado: true);
        cadastroAntigo.Identidade.Ativar();
        var repositorio = new RepositorioIdentidade(contexto);
        Assert.Equal(ResultadoPersistenciaCadastro.Salvo,
            await repositorio.TentarSalvarCadastroPendenteAtomico(cadastroAntigo, CancellationToken.None));

        Assert.Null(await repositorio.ObterPorChaveIdempotencia("chave-reutilizavel", CancellationToken.None));
        var cadastroNovo = CriarCadastro("chave-reutilizavel", "acesso-novo");

        Assert.Equal(ResultadoPersistenciaCadastro.Salvo,
            await repositorio.TentarSalvarCadastroPendenteAtomico(cadastroNovo, CancellationToken.None));
        Assert.Equal(2, await contexto.RegistrosIdempotenciaCadastro.CountAsync());
        Assert.Equal(1, await contexto.ChavesIdempotenciaAtivas.CountAsync());
        Assert.Equal(2, await contexto.Identidades.CountAsync());
    }

    [Fact]
    public async Task ChaveExpiradaDeCadastroPendenteContinuaReservada()
    {
        await using var contexto = await PrepararBanco();
        var cadastro = CriarCadastro("chave-pendente-expirada", "acesso-pendente", expirado: true);
        var repositorio = new RepositorioIdentidade(contexto);
        Assert.Equal(ResultadoPersistenciaCadastro.Salvo,
            await repositorio.TentarSalvarCadastroPendenteAtomico(cadastro, CancellationToken.None));

        Assert.NotNull(await repositorio.ObterPorChaveIdempotencia("chave-pendente-expirada", CancellationToken.None));
        Assert.Equal(ResultadoPersistenciaCadastro.ChaveIdempotenciaEmUso,
            await repositorio.TentarSalvarCadastroPendenteAtomico(
                CriarCadastro("chave-pendente-expirada", "outro-acesso"),
                CancellationToken.None));
        Assert.Equal(1, await contexto.RegistrosIdempotenciaCadastro.CountAsync());
        Assert.Equal(1, await contexto.Identidades.CountAsync());
    }

    [Fact]
    public async Task ModeloMapeiaTabelaIndiceUnicoEColacaoInsensivelAoCaso()
    {
        await using var contexto = await PrepararBanco();
        var modelo = contexto.GetService<IDesignTimeModel>().Model;
        var tipo = modelo.FindEntityType(typeof(ContaIdentidade))
            ?? throw new InvalidOperationException("O mapeamento da identidade não foi encontrado.");

        Assert.Equal("Identidades", tipo.GetTableName());
        Assert.Equal("utf8mb4_0900_as_ci", tipo.FindProperty(nameof(ContaIdentidade.IdentificadorAcesso))!.GetCollation());
        Assert.Contains(tipo.GetIndexes(), indice =>
            indice.IsUnique
            && indice.Properties.Single().Name == nameof(ContaIdentidade.IdentificadorAcesso));
        Assert.Equal("RegistrosIdempotenciaCadastro", modelo.FindEntityType(typeof(RegistroIdempotenciaCadastro))!.GetTableName());
        Assert.Equal("ChavesIdempotenciaAtivas", modelo.FindEntityType(typeof(ChaveIdempotenciaAtiva))!.GetTableName());
        Assert.Equal("EventosCaixaSaida", modelo.FindEntityType(typeof(EventoCaixaSaida))!.GetTableName());
    }

    private async Task<ContextoIdentidade> PrepararBanco()
    {
        var contexto = CriarContexto();
        await contexto.Database.EnsureDeletedAsync();
        await contexto.Database.MigrateAsync();
        return contexto;
    }

    private ContextoIdentidade CriarContexto()
    {
        var opcoes = new DbContextOptionsBuilder<ContextoIdentidade>()
            .UseMySQL(_banco.CadeiaConexao)
            .Options;
        return new ContextoIdentidade(opcoes);
    }

    private static DadosCadastroPendente CriarCadastro(
        string chaveIdempotencia = "chave-teste",
        string identificadorAcesso = "acesso-teste",
        Guid? identificadorOperacao = null,
        bool expirado = false)
    {
        var agora = expirado ? DateTime.UtcNow.AddHours(-25) : DateTime.UtcNow;
        var identidade = new ContaIdentidade(Guid.NewGuid(), identificadorAcesso, "hash-da-senha");
        return new DadosCadastroPendente(
            identidade,
            chaveIdempotencia,
            "impressao-digital",
            "v1",
            "verificador-segredo",
            "segredo-protegido",
            new SolicitacaoCriacaoPerfil(identidade.Identificador, identificadorOperacao ?? Guid.NewGuid()),
            agora,
            agora.AddHours(24));
    }
}
