using Usuarios.Aplicacao;
using Usuarios.Aplicacao.Contratos;
using Usuarios.Aplicacao.Modelos;
using Usuarios.Aplicacao.Servicos;
using Usuarios.Dominio;

namespace Usuarios.Aplicacao.Testes;

public sealed class TestesServicoCriacaoPerfil
{
    [Fact]
    public async Task CriacaoValidaDelegaIdentidadeEChaveNormalizadaAoRepositorio()
    {
        var identidadeId = Guid.NewGuid();
        var chave = Guid.NewGuid();
        var repositorio = new RepositorioPerfisFalso(ResultadoPersistenciaPerfil.Criado);
        var servico = CriarServico(repositorio, new RegistroEventosFalso());

        var resultado = await servico.CriarPerfilAsync(
            new SolicitacaoCriacaoPerfil(identidadeId, chave.ToString("D").ToUpperInvariant()),
            CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(ResultadoCriacaoPerfil.Criado, resultado.Valor);
        Assert.Equal(identidadeId, repositorio.Perfil?.IdentidadeId);
        Assert.Equal(chave, repositorio.IdentificadorOperacao);
    }

    [Fact]
    public async Task RepeticaoIdenticaRetornaResultadoIdempotente()
    {
        var repositorio = new RepositorioPerfisFalso(ResultadoPersistenciaPerfil.RepeticaoIdempotente);
        var servico = CriarServico(repositorio, new RegistroEventosFalso());

        var resultado = await servico.CriarPerfilAsync(
            new SolicitacaoCriacaoPerfil(Guid.NewGuid(), Guid.NewGuid().ToString("D")),
            CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(ResultadoCriacaoPerfil.RepeticaoIdempotente, resultado.Valor);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nao-e-guid")]
    [InlineData("{00000000-0000-0000-0000-000000000001}")]
    [InlineData("00000000000000000000000000000001")]
    [InlineData(" 00000000-0000-0000-0000-000000000001")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task ChaveInvalidaRetornaValidacaoSemAcessarRepositorio(string chave)
    {
        var repositorio = new RepositorioPerfisFalso(ResultadoPersistenciaPerfil.Criado);
        var servico = CriarServico(repositorio, new RegistroEventosFalso());

        var resultado = await servico.CriarPerfilAsync(
            new SolicitacaoCriacaoPerfil(Guid.NewGuid(), chave),
            CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.Validacao, Assert.Single(resultado.Erros).Categoria);
        Assert.Equal(0, repositorio.QuantidadeChamadas);
    }

    [Fact]
    public async Task IdentidadeVaziaRetornaValidacaoSemAcessarRepositorio()
    {
        var repositorio = new RepositorioPerfisFalso(ResultadoPersistenciaPerfil.Criado);
        var servico = CriarServico(repositorio, new RegistroEventosFalso());

        var resultado = await servico.CriarPerfilAsync(
            new SolicitacaoCriacaoPerfil(Guid.Empty, Guid.NewGuid().ToString("D")),
            CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.Validacao, Assert.Single(resultado.Erros).Categoria);
        Assert.Equal(0, repositorio.QuantidadeChamadas);
    }

    [Fact]
    public async Task ExcecaoDoRepositorioEhRegistradaEConvertidaEmFalhaInternaSegura()
    {
        var repositorio = new RepositorioPerfisFalso(new InvalidOperationException("detalhe confidencial"));
        var eventos = new RegistroEventosFalso();
        var servico = CriarServico(repositorio, eventos);

        var resultado = await servico.CriarPerfilAsync(
            new SolicitacaoCriacaoPerfil(Guid.NewGuid(), Guid.NewGuid().ToString("D")),
            CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.Interna, Assert.Single(resultado.Erros).Categoria);
        Assert.DoesNotContain("detalhe confidencial", resultado.Erros[0].Mensagem, StringComparison.Ordinal);
        Assert.NotNull(eventos.ExcecaoRegistrada);
    }

    [Fact]
    public async Task FalhaTransitoriaDoRepositorioPermaneceClassificadaComoTransitoria()
    {
        var repositorio = new RepositorioPerfisFalso(ResultadoPersistenciaPerfil.FalhaTransitoria);
        var servico = CriarServico(repositorio, new RegistroEventosFalso());

        var resultado = await servico.CriarPerfilAsync(
            new SolicitacaoCriacaoPerfil(Guid.NewGuid(), Guid.NewGuid().ToString("D")),
            CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.FalhaTransitoria, Assert.Single(resultado.Erros).Categoria);
    }

    [Fact]
    public async Task CancelamentoDoChamadorEhPropagado()
    {
        var servico = CriarServico(
            new RepositorioPerfisFalso(ResultadoPersistenciaPerfil.Criado),
            new RegistroEventosFalso());
        using var cancelamento = new CancellationTokenSource();
        cancelamento.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            servico.CriarPerfilAsync(
                new SolicitacaoCriacaoPerfil(Guid.NewGuid(), Guid.NewGuid().ToString("D")),
                cancelamento.Token));
    }

    private static IServicoCriacaoPerfil CriarServico(
        IRepositorioPerfis repositorio,
        IRegistroEventos eventos) =>
        new ServicoCriacaoPerfil(repositorio, eventos);

    private sealed class RepositorioPerfisFalso : IRepositorioPerfis
    {
        private readonly ResultadoPersistenciaPerfil? _resultado;
        private readonly Exception? _excecao;

        public RepositorioPerfisFalso(ResultadoPersistenciaPerfil resultado)
        {
            _resultado = resultado;
        }

        public RepositorioPerfisFalso(Exception excecao)
        {
            _excecao = excecao;
        }

        public int QuantidadeChamadas { get; private set; }

        public PerfilUsuario? Perfil { get; private set; }

        public Guid? IdentificadorOperacao { get; private set; }

        public Task<ResultadoPersistenciaPerfil> CriarAtomicoAsync(
            PerfilUsuario perfil,
            Guid identificadorOperacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeChamadas++;
            Perfil = perfil;
            IdentificadorOperacao = identificadorOperacao;
            if (_excecao is not null)
            {
                throw _excecao;
            }

            return Task.FromResult(_resultado!.Value);
        }
    }

    private sealed class RegistroEventosFalso : IRegistroEventos
    {
        public Exception? ExcecaoRegistrada { get; private set; }

        public void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }

        public void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao) =>
            ExcecaoRegistrada = excecao;
    }
}
