using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Servicos;
using Identidade.Dominio;

namespace Identidade.Aplicacao.Testes.Servicos;

public sealed class TestesServicoElegibilidadeAutenticacao
{
    [Fact]
    public async Task IdentidadeAtivaPodeProsseguirParaAutenticacao()
    {
        var identidade = CriarIdentidade(SituacaoCadastro.Ativo);
        var servico = CriarServico(identidade);

        var resultado = await servico.VerificarPodeAutenticar(identidade.Identificador, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.True(resultado.Valor);
        Assert.Empty(resultado.Erros);
    }

    [Theory]
    [InlineData(SituacaoCadastro.Pendente)]
    [InlineData(SituacaoCadastro.RevisaoNecessaria)]
    public async Task IdentidadeNaoAtivaNaoPodeAutenticar(SituacaoCadastro situacao)
    {
        var identidade = CriarIdentidade(situacao);
        var servico = CriarServico(identidade);

        var resultado = await servico.VerificarPodeAutenticar(identidade.Identificador, CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.False(resultado.Valor);
        Assert.Equal("As credenciais informadas não são válidas.", Assert.Single(resultado.Erros).Mensagem);
    }

    [Fact]
    public async Task IdentidadeInexistenteRetornaErroGenericoSemRegistrarEvento()
    {
        var eventos = new RegistroEventosFalso();
        var servico = new ServicoElegibilidadeAutenticacao(
            new RepositorioIdentidadeFalso((ContaIdentidade?)null),
            eventos);

        var resultado = await servico.VerificarPodeAutenticar(Guid.NewGuid(), CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal("As credenciais informadas não são válidas.", Assert.Single(resultado.Erros).Mensagem);
        Assert.Null(eventos.ExcecaoRegistrada);
    }

    [Fact]
    public async Task ExcecaoDoRepositorioRetornaErroSeguroERegistraDetalhesTecnicos()
    {
        var excecao = new InvalidOperationException("Detalhe interno que não deve ser exposto.");
        var eventos = new RegistroEventosFalso();
        var servico = new ServicoElegibilidadeAutenticacao(
            new RepositorioIdentidadeFalso(excecao),
            eventos);

        var resultado = await servico.VerificarPodeAutenticar(Guid.NewGuid(), CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal("Não foi possível verificar as credenciais.", Assert.Single(resultado.Erros).Mensagem);
                Assert.DoesNotContain(excecao.Message, string.Join(" ", resultado.Erros.Select(erro => erro.Mensagem)));
        Assert.Same(excecao, eventos.ExcecaoRegistrada);
        Assert.Equal(nameof(ServicoElegibilidadeAutenticacao), eventos.NomeArquivo);
        Assert.Equal(nameof(ServicoElegibilidadeAutenticacao.VerificarPodeAutenticar), eventos.NomeMetodo);
        Assert.Equal("Não foi possível verificar a elegibilidade da identidade para autenticação.", eventos.Mensagem);
    }

    [Fact]
    public async Task CancelamentoDaOperacaoEhPropagadoSemRegistrarFalha()
    {
        using var cancelamento = new CancellationTokenSource();
        cancelamento.Cancel();
        var eventos = new RegistroEventosFalso();
        var servico = new ServicoElegibilidadeAutenticacao(
            new RepositorioIdentidadeFalso((ContaIdentidade?)null),
            eventos);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => servico.VerificarPodeAutenticar(Guid.NewGuid(), cancelamento.Token));

        Assert.Null(eventos.ExcecaoRegistrada);
    }

    private static ContaIdentidade CriarIdentidade(SituacaoCadastro situacao)
    {
        var identidade = new ContaIdentidade(Guid.NewGuid(), "acesso", "hash-da-senha");
        if (situacao == SituacaoCadastro.Ativo)
        {
            identidade.Ativar();
        }
        else if (situacao == SituacaoCadastro.RevisaoNecessaria)
        {
            identidade.MarcarParaRevisao();
        }

        return identidade;
    }

    private static ServicoElegibilidadeAutenticacao CriarServico(ContaIdentidade identidade) =>
        new(new RepositorioIdentidadeFalso(identidade), new RegistroEventosFalso());

    private sealed class RepositorioIdentidadeFalso : IRepositorioIdentidade
    {
        private readonly ContaIdentidade? _identidade;
        private readonly Exception? _excecao;

        public RepositorioIdentidadeFalso(ContaIdentidade? identidade)
        {
            _identidade = identidade;
        }

        public RepositorioIdentidadeFalso(Exception excecao)
        {
            _excecao = excecao;
        }

        public Task<ContaIdentidade?> ObterPorIdentificador(Guid identificador, CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            if (_excecao is not null)
            {
                return Task.FromException<ContaIdentidade?>(_excecao);
            }

            return Task.FromResult(_identidade);
        }

        public Task<ContaIdentidade?> ObterPorIdentificadorAcesso(string identificadorAcesso, CancellationToken tokenCancelamento) =>
            Task.FromResult(_identidade is not null && _identidade.IdentificadorAcesso == identificadorAcesso ? _identidade : null);

        public Task Salvar(ContaIdentidade identidade, CancellationToken tokenCancelamento) => Task.CompletedTask;

        public Task<bool> AtualizarHashSenhaSeAtual(
            Guid identificadorIdentidade,
            string hashAnterior,
            string hashNovo,
            CancellationToken tokenCancelamento) => Task.FromResult(false);
    }

    private sealed class RegistroEventosFalso : IRegistroEventos
    {
        public string? NomeArquivo { get; private set; }

        public string? NomeMetodo { get; private set; }

        public string? Mensagem { get; private set; }

        public Exception? ExcecaoRegistrada { get; private set; }

        public void RegistrarInformacao(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }

        public void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }

        public void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao)
        {
            NomeArquivo = nomeArquivo;
            NomeMetodo = nomeMetodo;
            Mensagem = mensagem;
            ExcecaoRegistrada = excecao;
        }

        public void RegistrarDepuracao(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }
    }
}
