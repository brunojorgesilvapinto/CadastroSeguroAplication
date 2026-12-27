using Identidade.Infraestrutura.Seguranca;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Identidade.Infraestrutura.Testes;

public sealed class TestesOpcoesIntegracaoHttpUsuarios
{
    [Theory]
    [InlineData("https://usuarios.exemplo", false)]
    [InlineData("https://localhost:7123", false)]
    public void HttpsEhPermitidoEmDevelopmentEProducao(string endereco, bool permitirHttp)
    {
        var opcoes = new OpcoesIntegracaoHttpUsuarios
        {
            EnderecoBase = endereco,
            PermitirHttpLocal = permitirHttp
        };

        opcoes.Validar(CriarAmbiente(Environments.Development));
        opcoes.Validar(CriarAmbiente(Environments.Production));
    }

    [Fact]
    public void HttpLoopbackEhPermitidoSomenteQuandoExplicitamenteHabilitadoEmDevelopment()
    {
        var opcoes = new OpcoesIntegracaoHttpUsuarios
        {
            EnderecoBase = "http://localhost:7123",
            PermitirHttpLocal = true
        };

        opcoes.Validar(CriarAmbiente(Environments.Development));

        Assert.Throws<InvalidOperationException>(() => opcoes.Validar(CriarAmbiente(Environments.Production)));
    }

    [Theory]
    [InlineData("http://usuarios.exemplo", true)]
    [InlineData("http://localhost:7123", false)]
    [InlineData("http://127.0.0.1:7123", false)]
    public void HttpRemotoOuSemOptInEhRejeitado(string endereco, bool permitirHttp)
    {
        var opcoes = new OpcoesIntegracaoHttpUsuarios
        {
            EnderecoBase = endereco,
            PermitirHttpLocal = permitirHttp
        };

        Assert.Throws<InvalidOperationException>(() => opcoes.Validar(CriarAmbiente(Environments.Development)));
    }

    [Theory]
    [InlineData("usuarios.exemplo")]
    [InlineData("ftp://usuarios.exemplo")]
    [InlineData("https://usuario:senha@usuarios.exemplo")]
    public void EnderecoInvalidoOuComCredenciaisEhRejeitado(string endereco)
    {
        var opcoes = new OpcoesIntegracaoHttpUsuarios { EnderecoBase = endereco };

        Assert.Throws<InvalidOperationException>(() => opcoes.Validar(CriarAmbiente(Environments.Development)));
    }

    [Fact]
    public void EnderecoNaoConfiguradoPermiteHospedagemSemAtivarIntegracao()
    {
        var opcoes = new OpcoesIntegracaoHttpUsuarios();

        opcoes.Validar(CriarAmbiente(Environments.Production));
    }

    private static IHostEnvironment CriarAmbiente(string nome) => new AmbienteHospedagemTeste(nome);

    private sealed class AmbienteHospedagemTeste(string nome) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = nome;

        public string ApplicationName { get; set; } = "Identidade.Infraestrutura.Testes";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
