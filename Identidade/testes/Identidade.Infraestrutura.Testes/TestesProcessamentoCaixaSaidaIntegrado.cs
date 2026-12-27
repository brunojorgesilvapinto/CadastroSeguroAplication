using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Aplicacao.Servicos;
using Identidade.Dominio;
using Identidade.Infraestrutura;
using Identidade.Infraestrutura.Persistencia;
using Identidade.Infraestrutura.Persistencia.Entidades;
using Identidade.Infraestrutura.Persistencia.Repositorios;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Identidade.Infraestrutura.Testes;

[Collection(ColecaoTestesMysql.Nome)]
public sealed class TestesProcessamentoCaixaSaidaIntegrado
{
    private readonly BancoMysqlDeTeste _banco;

    public TestesProcessamentoCaixaSaidaIntegrado(BancoMysqlDeTeste banco)
    {
        _banco = banco;
    }

    [Fact]
    public async Task ProcessamentoSincronoBackgroundLeaseConcorrenciaERetencaoSaoConsistentes()
    {
        var opcoesBanco = new DbContextOptionsBuilder<ContextoIdentidade>()
            .UseMySQL(_banco.CadeiaConexao)
            .Options;
        await using (var contexto = new ContextoIdentidade(opcoesBanco))
        {
            await contexto.Database.EnsureDeletedAsync();
            await contexto.Database.MigrateAsync();
        }

        var integracao = new IntegracaoUsuariosFalsa();
        using var provedor = CriarProvedor(integracao);
        using var escopo = provedor.CreateScope();
        var servicos = escopo.ServiceProvider;
        var repositorioCadastro = servicos.GetRequiredService<IRepositorioCadastroIdentidade>();
        var repositorioIdentidade = servicos.GetRequiredService<IRepositorioIdentidade>();
        var repositorioCaixa = servicos.GetRequiredService<IRepositorioProcessamentoCaixaSaida>();
        var processamento = servicos.GetRequiredService<IServicoProcessamentoCaixaSaida>();

        var cadastroConcluido = await PersistirCadastro(repositorioCadastro, "chave-concluida", "acesso-concluido");
        integracao.Adicionar(ResultadoHttp(true));
        var resultadoConcluido = await processamento.ProcessarOperacaoSincrona(
            cadastroConcluido.IdentificadorOperacao,
            CancellationToken.None);
        Assert.True(resultadoConcluido.Sucesso);
        Assert.Equal(SituacaoCadastro.Ativo, resultadoConcluido.Valor);

        var cadastroComRepeticao = await PersistirCadastro(repositorioCadastro, "chave-repetida", "acesso-repetido");
        integracao.Adicionar(ResultadoHttp(false, CategoriaErroAplicacao.FalhaTransitoria));
        integracao.Adicionar(ResultadoHttp(true));
        var resultadoRepetido = await processamento.ProcessarOperacaoSincrona(
            cadastroComRepeticao.IdentificadorOperacao,
            CancellationToken.None);
        Assert.True(resultadoRepetido.Sucesso);
        Assert.Equal(SituacaoCadastro.Ativo, resultadoRepetido.Valor);

        var cadastroEmRevisao = await PersistirCadastro(repositorioCadastro, "chave-revisao", "acesso-revisao");
        integracao.Adicionar(ResultadoHttp(false, CategoriaErroAplicacao.FalhaPermanente));
        var resultadoRevisao = await processamento.ProcessarOperacaoSincrona(
            cadastroEmRevisao.IdentificadorOperacao,
            CancellationToken.None);
        Assert.True(resultadoRevisao.Sucesso);
        Assert.Equal(SituacaoCadastro.RevisaoNecessaria, resultadoRevisao.Valor);

        var cadastroAdiado = await PersistirCadastro(repositorioCadastro, "chave-adiada", "acesso-adiado");
        integracao.Adicionar(ResultadoHttp(
            false,
            CategoriaErroAplicacao.FalhaTransitoria,
            DateTimeOffset.UtcNow.AddHours(1)));
        var resultadoAdiado = await processamento.ProcessarOperacaoSincrona(
            cadastroAdiado.IdentificadorOperacao,
            CancellationToken.None);
        Assert.True(resultadoAdiado.Sucesso);
        Assert.Equal(SituacaoCadastro.Pendente, resultadoAdiado.Valor);

        var cadastroBackground = await PersistirCadastro(repositorioCadastro, "chave-background", "acesso-background");
        integracao.Adicionar(ResultadoHttp(true));
        var quantidadeProcessada = await processamento.ProcessarPendentes(CancellationToken.None);
        Assert.True(quantidadeProcessada.Sucesso);
        Assert.Equal(1, quantidadeProcessada.Valor);
        Assert.Equal(SituacaoCadastro.Ativo,
            (await repositorioIdentidade.ObterPorIdentificador(
                cadastroBackground.IdentificadorIdentidade,
                CancellationToken.None))!.Situacao);

        var cadastroConcorrente = await PersistirCadastro(repositorioCadastro, "chave-concorrente-outbox", "acesso-concorrente-outbox");
        var agora = DateTime.UtcNow;
        var concessaoUm = Guid.NewGuid().ToString("N");
        var concessaoDois = Guid.NewGuid().ToString("N");
        await using var contextoUm = new ContextoIdentidade(opcoesBanco);
        await using var contextoDois = new ContextoIdentidade(opcoesBanco);
        var repositorioUm = new RepositorioIdentidade(contextoUm);
        var repositorioDois = new RepositorioIdentidade(contextoDois);

        var reivindicacoes = await Task.WhenAll(
            repositorioUm.TentarReivindicar(
                cadastroConcorrente.IdentificadorOperacao,
                concessaoUm,
                agora,
                45,
                CancellationToken.None),
            repositorioDois.TentarReivindicar(
                cadastroConcorrente.IdentificadorOperacao,
                concessaoDois,
                agora,
                45,
                CancellationToken.None));

        Assert.Single(reivindicacoes, quantidade => quantidade.HasValue);
        Assert.Single(reivindicacoes, quantidade => !quantidade.HasValue);

        var concessaoVencedora = reivindicacoes[0].HasValue ? concessaoUm : concessaoDois;
        var repositorioVencedor = reivindicacoes[0].HasValue ? repositorioUm : repositorioDois;
        var concessaoExpirada = await repositorioVencedor.RenovarConcessao(
            cadastroConcorrente.IdentificadorOperacao,
            concessaoVencedora,
            agora.AddSeconds(15),
            45,
            CancellationToken.None);
        Assert.True(concessaoExpirada);

        var concessaoNova = Guid.NewGuid().ToString("N");
        var quantidadeReivindicacoes = await repositorioDois.TentarReivindicar(
            cadastroConcorrente.IdentificadorOperacao,
            concessaoNova,
            agora.AddSeconds(61),
            45,
            CancellationToken.None);
        Assert.Equal(2, quantidadeReivindicacoes);
        Assert.False(await repositorioUm.ConcluirAtomico(
            cadastroConcorrente.IdentificadorOperacao,
            concessaoVencedora,
            agora.AddSeconds(62),
            CancellationToken.None));
        Assert.True(await repositorioDois.ConcluirAtomico(
            cadastroConcorrente.IdentificadorOperacao,
            concessaoNova,
            agora.AddSeconds(62),
            CancellationToken.None));

        var cadastroFinalizacaoConcorrente = await PersistirCadastro(
            repositorioCadastro,
            "chave-finalizacao-concorrente",
            "acesso-finalizacao-concorrente");
        var concessaoFinalizacao = Guid.NewGuid().ToString("N");
        Assert.Equal(1, await repositorioUm.TentarReivindicar(
            cadastroFinalizacaoConcorrente.IdentificadorOperacao,
            concessaoFinalizacao,
            DateTime.UtcNow,
            45,
            CancellationToken.None));

        var finalizacoesConcorrentes = await Task.WhenAll(
            repositorioUm.ConcluirAtomico(
                cadastroFinalizacaoConcorrente.IdentificadorOperacao,
                concessaoFinalizacao,
                DateTime.UtcNow,
                CancellationToken.None),
            repositorioDois.ConcluirAtomico(
                cadastroFinalizacaoConcorrente.IdentificadorOperacao,
                concessaoFinalizacao,
                DateTime.UtcNow,
                CancellationToken.None));
        Assert.Single(finalizacoesConcorrentes, finalizada => finalizada);
        Assert.Single(finalizacoesConcorrentes, finalizada => !finalizada);

        var registrosAntesDaRetencao = await contextoUm.RegistrosIdempotenciaCadastro
            .AsNoTracking()
            .ToListAsync();
        Assert.All(registrosAntesDaRetencao, registro => Assert.NotNull(registro.VerificadorSegredoConsulta));
        var removidos = await repositorioUm.RemoverSegredosConsultaExpirados(
            DateTime.UtcNow.AddDays(2),
            20,
            CancellationToken.None);
        Assert.Equal(6, removidos);

        var registrosDepoisDaRetencao = await contextoUm.RegistrosIdempotenciaCadastro
            .AsNoTracking()
            .ToListAsync();
        Assert.Equal(7, registrosDepoisDaRetencao.Count);
        Assert.Equal(6, registrosDepoisDaRetencao.Count(registro => registro.SegredoConsultaProtegido is null));
        Assert.All(registrosDepoisDaRetencao, registro => Assert.NotNull(registro.VerificadorSegredoConsulta));

        var eventosConcluidos = await contextoUm.EventosCaixaSaida
            .AsNoTracking()
            .CountAsync(evento => evento.Situacao == SituacaoEventoCaixaSaida.Concluido);
        var eventosEmRevisao = await contextoUm.EventosCaixaSaida
            .AsNoTracking()
            .CountAsync(evento => evento.Situacao == SituacaoEventoCaixaSaida.RevisaoNecessaria);
        var eventosPendentes = await contextoUm.EventosCaixaSaida
            .AsNoTracking()
            .CountAsync(evento => evento.Situacao == SituacaoEventoCaixaSaida.Pendente);
        Assert.Equal(5, eventosConcluidos);
        Assert.Equal(1, eventosEmRevisao);
        Assert.Equal(1, eventosPendentes);
        Assert.Equal(6, integracao.QuantidadeChamadas);
    }

    private ServiceProvider CriarProvedor(IntegracaoUsuariosFalsa integracao)
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        RegistroDependenciasPersistencia.AdicionarPersistenciaIdentidade(servicos, _banco.CadeiaConexao);
        servicos.AddScoped<IRepositorioProcessamentoCaixaSaida>(provedor =>
            provedor.GetRequiredService<RepositorioIdentidade>());
        servicos.AddSingleton<IIntegracaoHttpUsuarios>(integracao);
        servicos.AddSingleton<IRegistroEventos, RegistroEventos>();
        servicos.AddSingleton(new OpcoesCaixaSaida());
        servicos.AddSingleton<TimeProvider>(TimeProvider.System);
        servicos.AddSingleton<Random>(new AleatorioZero());
        servicos.AddScoped<IServicoProcessamentoCaixaSaida, ServicoProcessamentoCaixaSaida>();

        return servicos.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    private static async Task<SolicitacaoCriacaoPerfil> PersistirCadastro(
        IRepositorioCadastroIdentidade repositorio,
        string chaveIdempotencia,
        string identificadorAcesso)
    {
        var identidade = new ContaIdentidade(Guid.NewGuid(), identificadorAcesso, "hash-de-teste");
        var solicitacao = new SolicitacaoCriacaoPerfil(identidade.Identificador, Guid.NewGuid());
        var agora = DateTime.UtcNow;
        var cadastro = new DadosCadastroPendente(
            identidade,
            chaveIdempotencia,
            "impressao-digital-de-teste",
            "v1",
            "verificador-de-teste",
            "segredo-protegido-de-teste",
            solicitacao,
            agora,
            agora.AddHours(24));

        Assert.Equal(
            ResultadoPersistenciaCadastro.Salvo,
            await repositorio.TentarSalvarCadastroPendenteAtomico(cadastro, CancellationToken.None));
        return solicitacao;
    }

    private static Resultado<bool> ResultadoHttp(
        bool sucesso,
        CategoriaErroAplicacao categoria = CategoriaErroAplicacao.FalhaTransitoria,
        DateTimeOffset? tentarNovamenteEmUtc = null) =>
        sucesso
            ? Resultado<bool>.CriarSucesso(true)
            : Resultado<bool>.CriarFalha(new ErroAplicacao(
                categoria,
                "FalhaHttpDeTeste",
                "Falha de integração de teste.",
                tentarNovamenteEmUtc));

    private sealed class IntegracaoUsuariosFalsa : IIntegracaoHttpUsuarios
    {
        private readonly Queue<Resultado<bool>> _resultados = new();

        public int QuantidadeChamadas { get; private set; }

        public void Adicionar(Resultado<bool> resultado) => _resultados.Enqueue(resultado);

        public Task<Resultado<bool>> CriarPerfil(
            SolicitacaoCriacaoPerfil solicitacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeChamadas++;
            return Task.FromResult(_resultados.Dequeue());
        }
    }

    private sealed class AleatorioZero : Random
    {
        public override double NextDouble() => 0;
    }
}
