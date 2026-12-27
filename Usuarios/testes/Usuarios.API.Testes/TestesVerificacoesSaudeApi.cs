using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Usuarios.Aplicacao.Contratos;
using Usuarios.Aplicacao.Modelos;

namespace Usuarios.API.Testes;

public sealed class TestesVerificacoesSaudeApi
{
    [Fact]
    public async Task VitalidadeNaoConsultaBancoNemJwks()
    {
        using var ambiente = new AmbienteSaude(true);
        using var cliente = ambiente.Fabrica.CreateClient();

        using var resposta = await cliente.GetAsync("/health/live");

        Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(resposta.Headers.GetValues("X-Correlation-Id").Single()));
        Assert.Equal(0, ambiente.Repositorio.QuantidadeChamadas);
        Assert.Equal(0, ambiente.Chaves.QuantidadeChamadas);
    }

    [Theory]
    [InlineData(true, System.Net.HttpStatusCode.OK)]
    [InlineData(false, System.Net.HttpStatusCode.ServiceUnavailable)]
    public async Task ProntidaoRefleteDisponibilidadeDoBancoESchema(bool disponivel, System.Net.HttpStatusCode esperado)
    {
        using var ambiente = new AmbienteSaude(disponivel);
        using var cliente = ambiente.Fabrica.CreateClient();

        using var resposta = await cliente.GetAsync("/health/ready");

        Assert.Equal(esperado, resposta.StatusCode);
        Assert.Equal(1, ambiente.Repositorio.QuantidadeChamadas);
        Assert.Equal(0, ambiente.Chaves.QuantidadeChamadas);
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("mysql", corpo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("exception", corpo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FalhaJwksNaoRetiraReadinessNemReiniciaAPlicacao()
    {
        using var ambiente = new AmbienteSaude(true);
        using var cliente = ambiente.Fabrica.CreateClient();

        using var prontidao = await cliente.GetAsync("/health/ready");
        using var vitalidade = await cliente.GetAsync("/health/live");

        Assert.Equal(System.Net.HttpStatusCode.OK, prontidao.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.OK, vitalidade.StatusCode);
        Assert.Equal(0, ambiente.Chaves.QuantidadeChamadas);
    }

    [Fact]
    public void ProducaoRejeitaAllowedHostsGlobal()
    {
        var repositorio = new RepositorioDisponibilidadeFalso(true);
        var chaves = new ConsultaChavesFalsa();
        using var fabrica = new FabricaApiTeste(repositorio, chaves, "Production", "*");

        Assert.ThrowsAny<InvalidOperationException>(() => fabrica.CreateClient());
    }

    private sealed class AmbienteSaude : IDisposable
    {
        public AmbienteSaude(bool bancoDisponivel)
        {
            Repositorio = new RepositorioDisponibilidadeFalso(bancoDisponivel);
            Chaves = new ConsultaChavesFalsa();
            Fabrica = new FabricaApiTeste(Repositorio, Chaves);
        }

        public RepositorioDisponibilidadeFalso Repositorio { get; }

        public ConsultaChavesFalsa Chaves { get; }

        public FabricaApiTeste Fabrica { get; }

        public void Dispose() => Fabrica.Dispose();
    }

    private sealed class FabricaApiTeste : WebApplicationFactory<Program>
    {
        private readonly IRepositorioDisponibilidadeBanco _repositorio;
        private readonly IConsultaChavesPublicas _chaves;
        private readonly string _ambiente;
        private readonly string? _hostsPermitidos;

        public FabricaApiTeste(
            IRepositorioDisponibilidadeBanco repositorio,
            IConsultaChavesPublicas chaves,
            string ambiente = "Development",
            string? hostsPermitidos = null)
        {
            _repositorio = repositorio;
            _chaves = chaves;
            _ambiente = ambiente;
            _hostsPermitidos = hostsPermitidos;
        }

        protected override void ConfigureWebHost(IWebHostBuilder construtor)
        {
            construtor.UseEnvironment(_ambiente);
            construtor.UseSetting("ConnectionStrings:Usuarios", "Server=localhost;Port=3306;Database=usuarios_teste");
            construtor.UseSetting("AutenticacaoServico:Emissor", "Emissor-Saude-Teste");
            construtor.UseSetting("AutenticacaoServico:Audiencia", "Audiencia-Saude-Teste");
            construtor.UseSetting("AutenticacaoServico:ClienteId", "cliente-saude-teste");
            construtor.UseSetting("AutenticacaoServico:EnderecoJwks", "https://jwks-saude.invalid/.well-known/jwks.json");
            if (_hostsPermitidos is not null)
            {
                construtor.UseSetting("AllowedHosts", _hostsPermitidos);
            }
            construtor.ConfigureAppConfiguration((_, configuracao) =>
                configuracao.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Usuarios"] = "Server=localhost;Port=3306;Database=usuarios_teste",
                    ["AutenticacaoServico:Emissor"] = "Emissor-Saude-Teste",
                    ["AutenticacaoServico:Audiencia"] = "Audiencia-Saude-Teste",
                    ["AutenticacaoServico:ClienteId"] = "cliente-saude-teste",
                    ["AutenticacaoServico:EnderecoJwks"] = "https://jwks-saude.invalid/.well-known/jwks.json"
                }));
            construtor.ConfigureTestServices(servicos =>
            {
                servicos.RemoveAll<IRepositorioDisponibilidadeBanco>();
                servicos.AddSingleton(_repositorio);
                servicos.RemoveAll<IConsultaChavesPublicas>();
                servicos.AddSingleton(_chaves);
            });
        }
    }

    private sealed class RepositorioDisponibilidadeFalso(bool disponivel) : IRepositorioDisponibilidadeBanco
    {
        public int QuantidadeChamadas { get; private set; }

        public Task<bool> BancoEEsquemaDisponiveisAsync(CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeChamadas++;
            return Task.FromResult(disponivel);
        }
    }

    private sealed class ConsultaChavesFalsa : IConsultaChavesPublicas
    {
        public int QuantidadeChamadas { get; private set; }

        public Task<Usuarios.Aplicacao.Resultado<ConjuntoChavesPublicas>> ConsultarAsync(
            bool forcarAtualizacao,
            CancellationToken tokenCancelamento)
        {
            QuantidadeChamadas++;
            return Task.FromResult(Usuarios.Aplicacao.Resultado<ConjuntoChavesPublicas>.CriarFalha(
                new Usuarios.Aplicacao.ErroAplicacao(
                    Usuarios.Aplicacao.CategoriaErroAplicacao.FalhaTransitoria,
                    "JwksIndisponivel",
                    "JWKS indisponível.")));
        }
    }
}
