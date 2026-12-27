using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Aplicacao.Servicos;
using Identidade.Dominio;

namespace Identidade.Aplicacao.Testes.Servicos;

public sealed class TestesServicoConsultaCadastro
{
    [Fact]
    public async Task SegredoValidoRetornaSomenteIdentificadorEEstado()
    {
        var ambiente = CriarAmbiente();
        ambiente.Repositorio.Registro = CriarRegistro(SituacaoCadastro.Pendente);

        var resultado = await ambiente.Servico.Consultar(
            new SolicitacaoConsultaCadastro(ambiente.Repositorio.Registro.IdentificadorIdentidade, "segredo-valido"),
            CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(ambiente.Repositorio.Registro.IdentificadorIdentidade, resultado.Valor!.IdentificadorIdentidade);
        Assert.Equal(SituacaoCadastro.Pendente, resultado.Valor.Situacao);
    }

    [Fact]
    public async Task IdentidadeInexistenteESegredoInvalidoNaoPermitemEnumeracao()
    {
        var ambiente = CriarAmbiente();

        var identidadeInexistente = await ambiente.Servico.Consultar(
            new SolicitacaoConsultaCadastro(Guid.NewGuid(), "segredo-invalido"),
            CancellationToken.None);
        ambiente.Repositorio.Registro = CriarRegistro(SituacaoCadastro.Ativo);
        var segredoInvalido = await ambiente.Servico.Consultar(
            new SolicitacaoConsultaCadastro(ambiente.Repositorio.Registro.IdentificadorIdentidade, "segredo-invalido"),
            CancellationToken.None);

        Assert.False(identidadeInexistente.Sucesso);
        Assert.False(segredoInvalido.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.FalhaPermanente, Assert.Single(identidadeInexistente.Erros).Categoria);
        Assert.Equal(Assert.Single(identidadeInexistente.Erros).Mensagem, Assert.Single(segredoInvalido.Erros).Mensagem);
    }

    [Fact]
    public async Task ExcecaoDoRepositorioRetornaFalhaInternaSemExporDetalhes()
    {
        var ambiente = CriarAmbiente();
        ambiente.Repositorio.Excecao = new InvalidOperationException("Detalhe interno do banco.");

        var resultado = await ambiente.Servico.Consultar(
            new SolicitacaoConsultaCadastro(Guid.NewGuid(), "segredo-valido"),
            CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.Interna, Assert.Single(resultado.Erros).Categoria);
        Assert.DoesNotContain("Detalhe interno do banco", resultado.Erros[0].Mensagem);
        Assert.NotNull(ambiente.Eventos.Excecao);
    }

    private static AmbienteConsulta CriarAmbiente()
    {
        var repositorio = new RepositorioCadastroFalso();
        var protecao = new ProtecaoSegredoFalsa();
        var eventos = new RegistroEventosFalso();
        return new AmbienteConsulta(
            repositorio,
            eventos,
            new ServicoConsultaCadastro(repositorio, protecao, eventos));
    }

    private static RegistroCadastroIdempotente CriarRegistro(SituacaoCadastro situacao) =>
        new(Guid.NewGuid(), situacao, "impressao", "v1", "verificador", "protegido", DateTime.UtcNow, DateTime.UtcNow.AddHours(24));

    private sealed record AmbienteConsulta(
        RepositorioCadastroFalso Repositorio,
        RegistroEventosFalso Eventos,
        ServicoConsultaCadastro Servico);

    private sealed class RepositorioCadastroFalso : IRepositorioCadastroIdentidade
    {
        public RegistroCadastroIdempotente? Registro { get; set; }

        public Exception? Excecao { get; set; }

        public Task<RegistroCadastroIdempotente?> ObterPorChaveIdempotencia(
            string chaveIdempotencia,
            CancellationToken tokenCancelamento) =>
            Task.FromResult<RegistroCadastroIdempotente?>(null);

        public Task<RegistroCadastroIdempotente?> ObterPorIdentificadorIdentidade(
            Guid identificadorIdentidade,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            if (Excecao is not null)
            {
                return Task.FromException<RegistroCadastroIdempotente?>(Excecao);
            }

            return Task.FromResult(Registro?.IdentificadorIdentidade == identificadorIdentidade ? Registro : null);
        }

        public Task<bool> ExisteCadastroQueDependeDaVersaoImpressao(
            string versaoChaveImpressao,
            DateTime agoraUtc,
            CancellationToken tokenCancelamento) => Task.FromResult(false);

        public Task<ResultadoPersistenciaCadastro> TentarSalvarCadastroPendenteAtomico(
            DadosCadastroPendente cadastro,
            CancellationToken tokenCancelamento) =>
            Task.FromResult(ResultadoPersistenciaCadastro.Salvo);
    }

    private sealed class ProtecaoSegredoFalsa : IProtecaoSegredoConsulta
    {
        public Task<MaterialSegredoConsulta> Criar(CancellationToken tokenCancelamento) =>
            Task.FromResult(new MaterialSegredoConsulta("segredo", "verificador", "protegido"));

        public Task<string> Recuperar(string valorProtegido, CancellationToken tokenCancelamento) =>
            Task.FromResult("segredo");

        public Task<bool> Verificar(string segredo, string verificador, CancellationToken tokenCancelamento) =>
            Task.FromResult(segredo == "segredo-valido" && verificador == "verificador");
    }

    private sealed class RegistroEventosFalso : IRegistroEventos
    {
        public Exception? Excecao { get; private set; }

        public void RegistrarInformacao(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }

        public void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }

        public void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao) =>
            Excecao = excecao;

        public void RegistrarDepuracao(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }
    }
}
