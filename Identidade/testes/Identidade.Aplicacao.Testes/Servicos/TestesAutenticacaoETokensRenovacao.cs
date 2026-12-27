using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Aplicacao.Servicos;
using Identidade.Dominio;

namespace Identidade.Aplicacao.Testes.Servicos;

public sealed class TestesAutenticacaoETokensRenovacao
{
    [Fact]
    public async Task AutenticacaoAtivaEmiteTokensEPersisteSomentePeloContratoDoRepositorio()
    {
        var ambiente = CriarAmbienteAutenticacao(SituacaoCadastro.Ativo);

        var resultado = await ambiente.Servico.Autenticar(
            new SolicitacaoAutenticacao("acesso-teste", "senha-correta"),
            CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal("token-acesso-teste", resultado.Valor!.TokenAcesso);
        Assert.Equal("token-renovacao-teste", resultado.Valor.TokenRenovacao);
        Assert.Equal(1, ambiente.Emissor.QuantidadeEmissoes);
        Assert.Equal("token-renovacao-teste", ambiente.RepositorioTokens.TokenPersistido);
    }

    [Fact]
    public async Task AutenticacaoAtualizaHashQuandoCodificadorSolicitaRehash()
    {
        var ambiente = CriarAmbienteAutenticacao(SituacaoCadastro.Ativo);
        ambiente.ProtecaoCredenciais.Verificacao = new ResultadoVerificacaoSenha(true, true);

        var resultado = await ambiente.Servico.Autenticar(
            new SolicitacaoAutenticacao("acesso-teste", "senha-correta"),
            CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal("hash-atualizado", ambiente.RepositorioIdentidade.HashNovo);
        Assert.Equal(1, ambiente.RepositorioIdentidade.QuantidadeAtualizacoesHash);
        Assert.Equal(1, ambiente.ProtecaoCredenciais.QuantidadeGeracoesHash);
    }

    [Fact]
    public async Task CredenciaisInvalidasEIdentidadeInativaCompartilhamRespostaGenerica()
    {
        var ambiente = CriarAmbienteAutenticacao(SituacaoCadastro.Ativo);
        var senhaInvalida = await ambiente.Servico.Autenticar(
            new SolicitacaoAutenticacao("acesso-teste", "senha-incorreta"),
            CancellationToken.None);

        var ambienteRevisao = CriarAmbienteAutenticacao(SituacaoCadastro.RevisaoNecessaria);
        var identidadeInativa = await ambienteRevisao.Servico.Autenticar(
            new SolicitacaoAutenticacao("acesso-teste", "senha-correta"),
            CancellationToken.None);
        ambiente.RepositorioIdentidade.Identidade = null;
        var identidadeInexistente = await ambiente.Servico.Autenticar(
            new SolicitacaoAutenticacao("acesso-inexistente", "senha-correta"),
            CancellationToken.None);

        Assert.Equal(Assert.Single(senhaInvalida.Erros).Mensagem, Assert.Single(identidadeInativa.Erros).Mensagem);
        Assert.Equal(Assert.Single(senhaInvalida.Erros).Mensagem, Assert.Single(identidadeInexistente.Erros).Mensagem);
        Assert.Equal(0, ambiente.Emissor.QuantidadeEmissoes);
    }

    [Fact]
    public async Task RenovacaoRotacionaTokensEReutilizacaoRevogaFamilia()
    {
        var ambiente = CriarAmbienteRenovacao();

        var renovacao = await ambiente.Servico.Renovar("token-anterior", CancellationToken.None);

        Assert.True(renovacao.Sucesso);
        Assert.Equal("token-acesso-teste", renovacao.Valor!.TokenAcesso);
        Assert.Equal("token-renovacao-teste", renovacao.Valor.TokenRenovacao);
        Assert.Equal("token-anterior", ambiente.RepositorioTokens.TokenRotacionado);
        Assert.Equal("token-renovacao-teste", ambiente.RepositorioTokens.TokenSubstituto);

        ambiente.RepositorioTokens.Registro = ambiente.RepositorioTokens.Registro! with
        {
            IdentificadorSubstituto = Guid.NewGuid()
        };
        var reutilizacao = await ambiente.Servico.Renovar("token-anterior", CancellationToken.None);

        Assert.False(reutilizacao.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.FalhaPermanente, Assert.Single(reutilizacao.Erros).Categoria);
        Assert.Equal(1, ambiente.RepositorioTokens.QuantidadeRevogacoesFamilia);
        Assert.Equal("O token de renovação não é válido.", Assert.Single(reutilizacao.Erros).Mensagem);
    }

    [Fact]
    public async Task RevogacaoDeTokenDesconhecidoNaoPermiteEnumeracao()
    {
        var ambiente = CriarAmbienteRenovacao();

        var resultado = await ambiente.Servico.Revogar("token-desconhecido", CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(1, ambiente.RepositorioTokens.QuantidadeRevogacoesFamilia);
    }

    private static AmbienteAutenticacao CriarAmbienteAutenticacao(SituacaoCadastro situacao)
    {
        var identidade = new ContaIdentidade(Guid.NewGuid(), "acesso-teste", "hash-teste");
        if (situacao == SituacaoCadastro.Ativo)
        {
            identidade.Ativar();
        }
        else if (situacao == SituacaoCadastro.RevisaoNecessaria)
        {
            identidade.MarcarParaRevisao();
        }

        var repositorioIdentidade = new RepositorioIdentidadeFalso { Identidade = identidade };
        var protecaoCredenciais = new ProtecaoCredenciaisFalsa();
        var registroEventos = new RegistroEventosFalso();
        var emissor = new EmissorTokensFalso();
        var repositorioTokens = new RepositorioTokensFalso();
        var elegibilidade = new ServicoElegibilidadeAutenticacao(repositorioIdentidade, registroEventos);
        var servico = new ServicoAutenticacao(
            repositorioIdentidade,
            protecaoCredenciais,
            elegibilidade,
            emissor,
            repositorioTokens,
            registroEventos,
            TimeProvider.System);

        return new AmbienteAutenticacao(repositorioIdentidade, protecaoCredenciais, emissor, repositorioTokens, servico);
    }

    private static AmbienteRenovacao CriarAmbienteRenovacao()
    {
        var emissor = new EmissorTokensFalso();
        var repositorioTokens = new RepositorioTokensFalso
        {
            Registro = new RegistroTokenRenovacaoConsultado(
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                DateTime.UtcNow.AddDays(2),
                null,
                null,
                SituacaoCadastro.Ativo)
        };
        var eventos = new RegistroEventosFalso();
        var servico = new ServicoTokensRenovacao(
            repositorioTokens,
            emissor,
            eventos,
            TimeProvider.System);

        return new AmbienteRenovacao(repositorioTokens, servico);
    }

    private sealed record AmbienteAutenticacao(
        RepositorioIdentidadeFalso RepositorioIdentidade,
        ProtecaoCredenciaisFalsa ProtecaoCredenciais,
        EmissorTokensFalso Emissor,
        RepositorioTokensFalso RepositorioTokens,
        ServicoAutenticacao Servico);

    private sealed record AmbienteRenovacao(
        RepositorioTokensFalso RepositorioTokens,
        ServicoTokensRenovacao Servico);

    private sealed class RepositorioIdentidadeFalso : IRepositorioIdentidade
    {
        public ContaIdentidade? Identidade { get; set; }

        public string? HashNovo { get; private set; }

        public int QuantidadeAtualizacoesHash { get; private set; }

        public Task<ContaIdentidade?> ObterPorIdentificador(Guid identificador, CancellationToken tokenCancelamento) =>
            Task.FromResult(Identidade?.Identificador == identificador ? Identidade : null);

        public Task<ContaIdentidade?> ObterPorIdentificadorAcesso(string identificadorAcesso, CancellationToken tokenCancelamento) =>
            Task.FromResult(Identidade is not null
                && string.Equals(Identidade.IdentificadorAcesso, identificadorAcesso, StringComparison.Ordinal)
                    ? Identidade
                    : null);

        public Task Salvar(ContaIdentidade identidade, CancellationToken tokenCancelamento)
        {
            Identidade = identidade;
            return Task.CompletedTask;
        }

        public Task<bool> AtualizarHashSenhaSeAtual(
            Guid identificadorIdentidade,
            string hashAnterior,
            string hashNovo,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeAtualizacoesHash++;
            HashNovo = hashNovo;
            return Task.FromResult(true);
        }
    }

    private sealed class ProtecaoCredenciaisFalsa : IProtecaoCredenciais
    {
        public ResultadoVerificacaoSenha Verificacao { get; set; } = new(true, false);

        public int QuantidadeGeracoesHash { get; private set; }

        public Task<string> GerarHashSenha(string senha, CancellationToken tokenCancelamento) =>
            Task.FromResult(IncrementarEObterHash());

        public Task<ResultadoVerificacaoSenha> VerificarSenha(string senha, string hashSenha, CancellationToken tokenCancelamento) =>
            Task.FromResult(senha == "senha-correta" && hashSenha == "hash-teste"
                ? Verificacao
                : new ResultadoVerificacaoSenha(false, false));

        private string IncrementarEObterHash()
        {
            QuantidadeGeracoesHash++;
            return "hash-atualizado";
        }
    }

    private sealed class EmissorTokensFalso : IEmissorTokens
    {
        public int QuantidadeEmissoes { get; private set; }

        public Task<Resultado<TokensAutenticacao>> Emitir(Guid identificadorIdentidade, CancellationToken tokenCancelamento)
        {
            QuantidadeEmissoes++;
            return Task.FromResult(Resultado<TokensAutenticacao>.CriarSucesso(new TokensAutenticacao(
                "token-acesso-teste",
                DateTimeOffset.UtcNow.AddMinutes(15),
                "token-renovacao-teste",
                DateTimeOffset.UtcNow.AddDays(7))));
        }
    }

    private sealed class RepositorioTokensFalso : IRepositorioTokensRenovacao
    {
        public string? TokenPersistido { get; private set; }

        public string? TokenRotacionado { get; private set; }

        public string? TokenSubstituto { get; private set; }

        public int QuantidadeRevogacoesFamilia { get; private set; }

        public RegistroTokenRenovacaoConsultado? Registro { get; set; }

        public Task<bool> CriarAtomico(
            Guid identificadorIdentidade,
            Guid identificadorFamilia,
            string tokenRenovacao,
            DateTime agoraUtc,
            DateTime expiraEmUtc,
            CancellationToken tokenCancelamento)
        {
            TokenPersistido = tokenRenovacao;
            return Task.FromResult(true);
        }

        public Task<RegistroTokenRenovacaoConsultado?> ObterPorToken(
            string tokenRenovacao,
            CancellationToken tokenCancelamento) =>
            Task.FromResult(Registro);

        public Task<ResultadoRotacaoToken> RotacionarAtomico(
            string tokenAnterior,
            string tokenNovo,
            DateTime agoraUtc,
            DateTime expiraEmUtc,
            CancellationToken tokenCancelamento)
        {
            TokenRotacionado = tokenAnterior;
            TokenSubstituto = tokenNovo;
            return Task.FromResult(ResultadoRotacaoToken.Rotacionado);
        }

        public Task RevogarFamiliaPorToken(
            string tokenRenovacao,
            DateTime agoraUtc,
            CancellationToken tokenCancelamento)
        {
            QuantidadeRevogacoesFamilia++;
            return Task.CompletedTask;
        }
    }

    private sealed class RegistroEventosFalso : IRegistroEventos
    {
        public void RegistrarInformacao(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }

        public void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }

        public void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao)
        {
        }

        public void RegistrarDepuracao(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }
    }
}
