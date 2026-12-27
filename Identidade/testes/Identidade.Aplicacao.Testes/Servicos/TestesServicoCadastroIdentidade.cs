using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Aplicacao.Servicos;
using Identidade.Dominio;

namespace Identidade.Aplicacao.Testes.Servicos;

public sealed class TestesServicoCadastroIdentidade
{
    [Fact]
    public async Task CadastroValidoPersisteIdentidadeIdempotenciaEEventoPendente()
    {
        var ambiente = CriarAmbiente();
        var solicitacao = CriarSolicitacao();

        var resultado = await ambiente.Servico.Cadastrar(solicitacao, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(SituacaoCadastro.Pendente, resultado.Valor!.Situacao);
        Assert.Equal(ambiente.ProtecaoSegredo.Material.Segredo, resultado.Valor.SegredoConsulta);
        Assert.NotEqual(Guid.Empty, resultado.Valor.IdentificadorIdentidade);
        Assert.NotNull(ambiente.Repositorio.DadosPersistidos);
        Assert.Equal(resultado.Valor.IdentificadorIdentidade, ambiente.Repositorio.DadosPersistidos.Identidade.Identificador);
        Assert.Equal("ACESSO-VALIDO", ambiente.Repositorio.DadosPersistidos.Identidade.IdentificadorAcesso);
        Assert.Equal("ACESSO-VALIDO", ambiente.ImpressaoDigital.SolicitacaoRecebida!.IdentificadorAcesso);
        Assert.Equal(SituacaoCadastro.Pendente, ambiente.Repositorio.DadosPersistidos.Identidade.Situacao);
        Assert.Equal(solicitacao.ChaveIdempotencia, ambiente.Repositorio.DadosPersistidos.ChaveIdempotencia);
        Assert.Equal(ambiente.ImpressaoDigital.Valor, ambiente.Repositorio.DadosPersistidos.ImpressaoDigitalSolicitacao);
        Assert.Equal(resultado.Valor.IdentificadorIdentidade, ambiente.Repositorio.DadosPersistidos.EventoCriacaoPerfil.IdentificadorIdentidade);
        Assert.NotEqual(Guid.Empty, ambiente.Repositorio.DadosPersistidos.EventoCriacaoPerfil.IdentificadorOperacao);
        Assert.Equal("hash-seguro-da-senha", ambiente.Repositorio.DadosPersistidos.Identidade.HashSenha);
        Assert.Equal(1, ambiente.Repositorio.QuantidadeTentativasSalvar);
        Assert.Equal(1, ambiente.Processamento.QuantidadeTentativasSincronas);
        Assert.Equal(1, ambiente.ProtecaoCredenciais.QuantidadeGeracoesHash);
        Assert.Equal(1, ambiente.ProtecaoSegredo.QuantidadeCriacoes);
        Assert.DoesNotContain(solicitacao.Senha, string.Join(" ", ambiente.Eventos.Mensagens));
    }

    [Fact]
    public async Task RepeticaoIdempotenteRetornaCadastroExistenteSemCriarOutro()
    {
        var ambiente = CriarAmbiente();
        ambiente.Repositorio.RegistroPrimeiraConsulta = CriarRegistroExistente(
            ambiente.ImpressaoDigital.Valor,
            SituacaoCadastro.Ativo);

        var resultado = await ambiente.Servico.Cadastrar(CriarSolicitacao(), CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(ambiente.Repositorio.RegistroPrimeiraConsulta.IdentificadorIdentidade, resultado.Valor!.IdentificadorIdentidade);
        Assert.Equal(SituacaoCadastro.Ativo, resultado.Valor.Situacao);
        Assert.Equal("segredo-recuperado", resultado.Valor.SegredoConsulta);
        Assert.Equal(0, ambiente.Repositorio.QuantidadeTentativasSalvar);
        Assert.Equal(0, ambiente.Processamento.QuantidadeTentativasSincronas);
        Assert.Equal(0, ambiente.ProtecaoCredenciais.QuantidadeGeracoesHash);
        Assert.Equal(0, ambiente.ProtecaoSegredo.QuantidadeCriacoes);
        Assert.Equal(1, ambiente.ProtecaoSegredo.QuantidadeRecuperacoes);
    }

    [Fact]
    public async Task RepeticaoPendenteUsaVersaoHmacPersistidaMesmoAposRotacao()
    {
        var ambiente = CriarAmbiente();
        ambiente.ImpressaoDigital.VersaoChaveAtiva = "v2";
        ambiente.Repositorio.RegistroPrimeiraConsulta = CriarRegistroExistente(
            ambiente.ImpressaoDigital.Valor,
            SituacaoCadastro.Pendente,
            "v1");

        var resultado = await ambiente.Servico.Cadastrar(CriarSolicitacao(), CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal("v1", ambiente.ImpressaoDigital.VersaoSolicitada);
    }

    [Fact]
    public async Task ChaveIdempotenteComConteudoDiferenteRetornaConflitoSemRevelarSegredo()
    {
        var ambiente = CriarAmbiente();
        ambiente.Repositorio.RegistroPrimeiraConsulta = CriarRegistroExistente("outra-impressao", SituacaoCadastro.Pendente);

        var resultado = await ambiente.Servico.Cadastrar(CriarSolicitacao(), CancellationToken.None);

        Assert.False(resultado.Sucesso);
        var erro = Assert.Single(resultado.Erros);
        Assert.Equal(CategoriaErroAplicacao.Conflito, erro.Categoria);
        Assert.Equal("ChaveIdempotenciaEmConflito", erro.Codigo);
        Assert.Equal(0, ambiente.ProtecaoSegredo.QuantidadeRecuperacoes);
        Assert.Equal(0, ambiente.Repositorio.QuantidadeTentativasSalvar);
    }

    [Theory]
    [InlineData("", "senha-valida", "chave-valida")]
    [InlineData("acesso-valido", "", "chave-valida")]
    [InlineData("acesso-valido", "senha-valida", "")]
    public async Task CadastroComCampoObrigatorioAusenteRetornaErrosDeValidacao(
        string identificadorAcesso,
        string senha,
        string chaveIdempotencia)
    {
        var ambiente = CriarAmbiente();
        var solicitacao = new SolicitacaoCadastroIdentidade(identificadorAcesso, senha, chaveIdempotencia);

        var resultado = await ambiente.Servico.Cadastrar(solicitacao, CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.Validacao, Assert.Single(resultado.Erros).Categoria);
        Assert.Equal(0, ambiente.ImpressaoDigital.QuantidadeGeracoes);
        Assert.Equal(0, ambiente.Repositorio.QuantidadeConsultas);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(129)]
    public async Task SenhaForaDosLimitesDaPoliticaNaoEhPersistida(int tamanhoSenha)
    {
        var ambiente = CriarAmbiente();
        var solicitacao = CriarSolicitacao() with { Senha = new string('a', tamanhoSenha) };

        var resultado = await ambiente.Servico.Cadastrar(solicitacao, CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal("SenhaForaDaPolitica", Assert.Single(resultado.Erros).Codigo);
        Assert.Equal(0, ambiente.Repositorio.QuantidadeTentativasSalvar);
        Assert.Equal(0, ambiente.Processamento.QuantidadeTentativasSincronas);
    }

    [Fact]
    public async Task IdentificadorDeAcessoJaExistenteRetornaConflitoSemPersistir()
    {
        var ambiente = CriarAmbiente();
        ambiente.RepositorioIdentidade.IdentidadeExistente = new ContaIdentidade(
            Guid.NewGuid(),
            "ACESSO-VALIDO",
            "hash-existente");

        var resultado = await ambiente.Servico.Cadastrar(CriarSolicitacao(), CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.Conflito, Assert.Single(resultado.Erros).Categoria);
        Assert.Equal(0, ambiente.Repositorio.QuantidadeTentativasSalvar);
    }

    [Fact]
    public async Task FalhaNaImpressaoDigitalRetornaErroSeguroERegistraExcecao()
    {
        var ambiente = CriarAmbiente();
        var excecao = new InvalidOperationException("Detalhe interno da impressão digital.");
        ambiente.ImpressaoDigital.Excecao = excecao;

        var resultado = await ambiente.Servico.Cadastrar(CriarSolicitacao(), CancellationToken.None);

        Assert.False(resultado.Sucesso);
        var erro = Assert.Single(resultado.Erros);
        Assert.Equal(CategoriaErroAplicacao.Interna, erro.Categoria);
        Assert.DoesNotContain(excecao.Message, erro.Mensagem);
        Assert.Same(excecao, ambiente.Eventos.ExcecaoRegistrada);
        Assert.Equal(nameof(ServicoCadastroIdentidade), ambiente.Eventos.NomeArquivo);
        Assert.Equal(nameof(ServicoCadastroIdentidade.Cadastrar), ambiente.Eventos.NomeMetodo);
        Assert.Equal(0, ambiente.Repositorio.QuantidadeTentativasSalvar);
    }

    [Fact]
    public async Task FalhaAoSalvarCadastroRetornaErroInternoSemExporExcecao()
    {
        var ambiente = CriarAmbiente();
        var excecao = new InvalidOperationException("Falha interna do armazenamento.");
        ambiente.Repositorio.ExcecaoSalvar = excecao;

        var resultado = await ambiente.Servico.Cadastrar(CriarSolicitacao(), CancellationToken.None);

        Assert.False(resultado.Sucesso);
        var erro = Assert.Single(resultado.Erros);
        Assert.Equal(CategoriaErroAplicacao.Interna, erro.Categoria);
        Assert.Equal("Não foi possível concluir o cadastro da identidade.", erro.Mensagem);
        Assert.DoesNotContain(excecao.Message, erro.Mensagem);
        Assert.Same(excecao, ambiente.Eventos.ExcecaoRegistrada);
    }

    [Fact]
    public async Task ColisaoConcorrenteComMesmaSolicitacaoRetornaCadastroPersistido()
    {
        var ambiente = CriarAmbiente();
        ambiente.Repositorio.ResultadoSalvar = ResultadoPersistenciaCadastro.ChaveIdempotenciaEmUso;
        ambiente.Repositorio.RegistroAposColisao = CriarRegistroExistente(
            ambiente.ImpressaoDigital.Valor,
            SituacaoCadastro.Pendente);

        var resultado = await ambiente.Servico.Cadastrar(CriarSolicitacao(), CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(ambiente.Repositorio.RegistroAposColisao.IdentificadorIdentidade, resultado.Valor!.IdentificadorIdentidade);
        Assert.Equal(2, ambiente.Repositorio.QuantidadeConsultas);
        Assert.Equal(1, ambiente.ProtecaoSegredo.QuantidadeRecuperacoes);
    }

    [Fact]
    public async Task ColisaoConcorrenteSemRegistroRecuperavelRetornaFalhaTransitoria()
    {
        var ambiente = CriarAmbiente();
        ambiente.Repositorio.ResultadoSalvar = ResultadoPersistenciaCadastro.ChaveIdempotenciaEmUso;

        var resultado = await ambiente.Servico.Cadastrar(CriarSolicitacao(), CancellationToken.None);

        Assert.False(resultado.Sucesso);
        var erro = Assert.Single(resultado.Erros);
        Assert.Equal(CategoriaErroAplicacao.FalhaTransitoria, erro.Categoria);
        Assert.Equal("CadastroConcorrenteIndeterminado", erro.Codigo);
    }

    [Fact]
    public async Task CancelamentoEhPropagadoSemRegistrarFalhaInterna()
    {
        using var cancelamento = new CancellationTokenSource();
        cancelamento.Cancel();
        var ambiente = CriarAmbiente();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ambiente.Servico.Cadastrar(CriarSolicitacao(), cancelamento.Token));

        Assert.Null(ambiente.Eventos.ExcecaoRegistrada);
    }

    private static AmbienteCadastro CriarAmbiente()
    {
        var repositorio = new RepositorioCadastroFalso();
        var repositorioIdentidade = new RepositorioIdentidadeFalso();
        var protecaoCredenciais = new ProtecaoCredenciaisFalsa();
        var impressaoDigital = new ImpressaoDigitalFalsa();
        var protecaoSegredo = new ProtecaoSegredoFalsa();
        var eventos = new RegistroEventosFalso();
        var processamento = new ProcessamentoCaixaSaidaFalso();
        var servico = new ServicoCadastroIdentidade(
            repositorio,
            repositorioIdentidade,
            protecaoCredenciais,
            impressaoDigital,
            protecaoSegredo,
            eventos,
            processamento);

        return new AmbienteCadastro(
            repositorio,
            repositorioIdentidade,
            protecaoCredenciais,
            impressaoDigital,
            protecaoSegredo,
            eventos,
            processamento,
            servico);
    }

    private static SolicitacaoCadastroIdentidade CriarSolicitacao() =>
        new("acesso-valido", "senha-secreta", "chave-idempotencia");

    private static RegistroCadastroIdempotente CriarRegistroExistente(
        string impressaoDigital,
        SituacaoCadastro situacao,
        string versaoChave = "v1") =>
        new(Guid.NewGuid(), situacao, impressaoDigital, versaoChave, "verificador-protegido", "segredo-protegido", DateTime.UtcNow, DateTime.UtcNow.AddHours(24));

    private sealed record AmbienteCadastro(
        RepositorioCadastroFalso Repositorio,
        RepositorioIdentidadeFalso RepositorioIdentidade,
        ProtecaoCredenciaisFalsa ProtecaoCredenciais,
        ImpressaoDigitalFalsa ImpressaoDigital,
        ProtecaoSegredoFalsa ProtecaoSegredo,
        RegistroEventosFalso Eventos,
        ProcessamentoCaixaSaidaFalso Processamento,
        ServicoCadastroIdentidade Servico);

    private sealed class ProcessamentoCaixaSaidaFalso : IServicoProcessamentoCaixaSaida
    {
        public int QuantidadeTentativasSincronas { get; private set; }

        public SituacaoCadastro SituacaoResultado { get; set; } = SituacaoCadastro.Pendente;

        public Task<Resultado<SituacaoCadastro>> ProcessarOperacaoSincrona(
            Guid identificadorOperacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeTentativasSincronas++;
            return Task.FromResult(Resultado<SituacaoCadastro>.CriarSucesso(SituacaoResultado));
        }

        public Task<Resultado<int>> ProcessarPendentes(CancellationToken tokenCancelamento) =>
            Task.FromResult(Resultado<int>.CriarSucesso(0));
    }

    private sealed class RepositorioCadastroFalso : IRepositorioCadastroIdentidade
    {
        public RegistroCadastroIdempotente? RegistroPrimeiraConsulta { get; set; }

        public RegistroCadastroIdempotente? RegistroAposColisao { get; set; }

        public ResultadoPersistenciaCadastro ResultadoSalvar { get; set; } = ResultadoPersistenciaCadastro.Salvo;

        public Exception? ExcecaoSalvar { get; set; }

        public DadosCadastroPendente? DadosPersistidos { get; private set; }

        public int QuantidadeConsultas { get; private set; }

        public int QuantidadeTentativasSalvar { get; private set; }

        public Task<RegistroCadastroIdempotente?> ObterPorChaveIdempotencia(
            string chaveIdempotencia,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeConsultas++;
            return Task.FromResult(QuantidadeConsultas == 1
                ? RegistroPrimeiraConsulta
                : RegistroAposColisao ?? RegistroPrimeiraConsulta);
        }

        public Task<RegistroCadastroIdempotente?> ObterPorIdentificadorIdentidade(
            Guid identificadorIdentidade,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            return Task.FromResult<RegistroCadastroIdempotente?>(null);
        }

        public Task<bool> ExisteCadastroQueDependeDaVersaoImpressao(
            string versaoChaveImpressao,
            DateTime agoraUtc,
            CancellationToken tokenCancelamento) => Task.FromResult(false);

        public Task<ResultadoPersistenciaCadastro> TentarSalvarCadastroPendenteAtomico(
            DadosCadastroPendente cadastro,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeTentativasSalvar++;
            if (ExcecaoSalvar is not null)
            {
                return Task.FromException<ResultadoPersistenciaCadastro>(ExcecaoSalvar);
            }

            if (ResultadoSalvar == ResultadoPersistenciaCadastro.Salvo)
            {
                DadosPersistidos = cadastro;
            }

            return Task.FromResult(ResultadoSalvar);
        }
    }

    private sealed class RepositorioIdentidadeFalso : IRepositorioIdentidade
    {
        public ContaIdentidade? IdentidadeExistente { get; set; }

        public Task<ContaIdentidade?> ObterPorIdentificador(Guid identificador, CancellationToken tokenCancelamento) =>
            Task.FromResult<ContaIdentidade?>(null);

        public Task<ContaIdentidade?> ObterPorIdentificadorAcesso(string identificadorAcesso, CancellationToken tokenCancelamento) =>
            Task.FromResult(IdentidadeExistente);

        public Task Salvar(ContaIdentidade identidade, CancellationToken tokenCancelamento) => Task.CompletedTask;

        public Task<bool> AtualizarHashSenhaSeAtual(
            Guid identificadorIdentidade,
            string hashAnterior,
            string hashNovo,
            CancellationToken tokenCancelamento) => Task.FromResult(false);
    }

    private sealed class ImpressaoDigitalFalsa : IImpressaoDigitalCadastro
    {
        public string VersaoChaveAtiva { get; set; } = "v1";

        public string? VersaoSolicitada { get; private set; }

        public string Valor { get; set; } = "impressao-digital-cadastro";

        public SolicitacaoCadastroIdentidade? SolicitacaoRecebida { get; private set; }

        public Exception? Excecao { get; set; }

        public int QuantidadeGeracoes { get; private set; }

        public Task<string> Gerar(SolicitacaoCadastroIdentidade solicitacao, CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeGeracoes++;
            SolicitacaoRecebida = solicitacao;
            return Excecao is null ? Task.FromResult(Valor) : Task.FromException<string>(Excecao);
        }

        public Task<string> Gerar(
            SolicitacaoCadastroIdentidade solicitacao,
            string versaoChave,
            CancellationToken tokenCancelamento)
        {
            VersaoSolicitada = versaoChave;
            return Gerar(solicitacao, tokenCancelamento);
        }
    }

    private sealed class ProtecaoCredenciaisFalsa : IProtecaoCredenciais
    {
        public int QuantidadeGeracoesHash { get; private set; }

        public Task<string> GerarHashSenha(string senha, CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeGeracoesHash++;
            return Task.FromResult("hash-seguro-da-senha");
        }

        public Task<ResultadoVerificacaoSenha> VerificarSenha(string senha, string hashSenha, CancellationToken tokenCancelamento) =>
            Task.FromResult(new ResultadoVerificacaoSenha(true, false));
    }

    private sealed class ProtecaoSegredoFalsa : IProtecaoSegredoConsulta
    {
        public MaterialSegredoConsulta Material { get; set; } = new(
            "segredo-de-consulta",
            "verificador-protegido",
            "segredo-protegido");

        public int QuantidadeCriacoes { get; private set; }

        public int QuantidadeRecuperacoes { get; private set; }

        public Task<MaterialSegredoConsulta> Criar(CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeCriacoes++;
            return Task.FromResult(Material);
        }

        public Task<string> Recuperar(string valorProtegido, CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeRecuperacoes++;
            return Task.FromResult("segredo-recuperado");
        }

        public Task<bool> Verificar(string segredo, string verificador, CancellationToken tokenCancelamento) =>
            Task.FromResult(true);
    }

    private sealed class RegistroEventosFalso : IRegistroEventos
    {
        public List<string> Mensagens { get; } = [];

        public string? NomeArquivo { get; private set; }

        public string? NomeMetodo { get; private set; }

        public string? Mensagem { get; private set; }

        public Exception? ExcecaoRegistrada { get; private set; }

        public void RegistrarInformacao(string nomeArquivo, string nomeMetodo, string mensagem)
        {
            Mensagens.Add(mensagem);
        }

        public void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem)
        {
            Mensagens.Add(mensagem);
        }

        public void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao)
        {
            NomeArquivo = nomeArquivo;
            NomeMetodo = nomeMetodo;
            Mensagem = mensagem;
            ExcecaoRegistrada = excecao;
            Mensagens.Add(mensagem);
        }

        public void RegistrarDepuracao(string nomeArquivo, string nomeMetodo, string mensagem)
        {
            Mensagens.Add(mensagem);
        }
    }
}
