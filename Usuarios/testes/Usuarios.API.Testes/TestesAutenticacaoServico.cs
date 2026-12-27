using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Usuarios.API.Configuracao;
using Usuarios.Aplicacao;
using Usuarios.Aplicacao.Contratos;
using Usuarios.Aplicacao.Modelos;

namespace Usuarios.API.Testes;

public sealed class TestesAutenticacaoServico
{
    private const string EmissorEsperado = "Emissor-Teste";
    private const string AudienciaEsperada = "Audiencia-Teste";
    private const string ClientePermitido = "cliente-servico-teste";
    private const string KidValido = "kid-teste";

    [Fact]
    public async Task TokenValidoRS256ComClaimsEsperadasEhAutorizado()
    {
        using var ambiente = new AmbienteAutenticacao();
        using var cliente = ambiente.Fabrica.CreateClient();
        using var requisicao = CriarRequisicao(CriarToken(ambiente.ChavePrivada));

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(System.Net.HttpStatusCode.NoContent, resposta.StatusCode);
        Assert.Equal(1, ambiente.Chaves.QuantidadeConsultas);
    }

    [Fact]
    public async Task AusenciaDeTokenRetorna401()
    {
        using var ambiente = new AmbienteAutenticacao();
        using var cliente = ambiente.Fabrica.CreateClient();

        using var resposta = await cliente.GetAsync("/_teste/autenticacao");

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Theory]
    [InlineData("Outro-Emissor", AudienciaEsperada, "perfis:criar", ClientePermitido)]
    [InlineData(EmissorEsperado, "Outra-Audiencia", "perfis:criar", ClientePermitido)]
    [InlineData(EmissorEsperado, AudienciaEsperada, "outro:escopo", ClientePermitido)]
    [InlineData(EmissorEsperado, AudienciaEsperada, "perfis:criar", "outro-cliente")]
    public async Task ClaimsInvalidasRetornam401Ou403(
        string emissor,
        string audiencia,
        string escopo,
        string clienteId)
    {
        using var ambiente = new AmbienteAutenticacao();
        using var cliente = ambiente.Fabrica.CreateClient();
        using var requisicao = CriarRequisicao(CriarToken(
            ambiente.ChavePrivada,
            emissor: emissor,
            audiencia: audiencia,
            escopo: escopo,
            clienteId: clienteId));

        using var resposta = await cliente.SendAsync(requisicao);

        var statusEsperado = emissor != EmissorEsperado || audiencia != AudienciaEsperada
            ? System.Net.HttpStatusCode.Unauthorized
            : System.Net.HttpStatusCode.Forbidden;
        Assert.Equal(statusEsperado, resposta.StatusCode);
    }

    [Fact]
    public async Task TokenExpiradoEhRejeitado()
    {
        using var ambiente = new AmbienteAutenticacao();
        using var cliente = ambiente.Fabrica.CreateClient();
        using var requisicao = CriarRequisicao(CriarToken(
            ambiente.ChavePrivada,
            emitidoEmUtc: DateTime.UtcNow.AddMinutes(-10),
            expiraEmUtc: DateTime.UtcNow.AddMinutes(-2)));

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task KidDesconhecidoForcaUmaAtualizacaoEContinuaNegandoToken()
    {
        using var ambiente = new AmbienteAutenticacao();
        using var cliente = ambiente.Fabrica.CreateClient();
        using var requisicao = CriarRequisicao(CriarToken(ambiente.ChavePrivada, kid: "kid-desconhecido"));

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, resposta.StatusCode);
        Assert.Equal(2, ambiente.Chaves.QuantidadeConsultas);
        Assert.Equal(1, ambiente.Chaves.QuantidadeAtualizacoesForcadas);
    }

    [Fact]
    public async Task IndisponibilidadeJwksRetorna503ComRetryAfter()
    {
        using var ambiente = new AmbienteAutenticacao(jwksIndisponivel: true);
        using var cliente = ambiente.Fabrica.CreateClient();
        using var requisicao = CriarRequisicao(CriarToken(ambiente.ChavePrivada));

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(System.Net.HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        Assert.NotNull(resposta.Headers.RetryAfter);
        Assert.Equal(TimeSpan.FromSeconds(5), resposta.Headers.RetryAfter!.Delta);
    }

    [Fact]
    public async Task TokenComVidaMaiorQueTrezentosSegundosEhRejeitado()
    {
        using var ambiente = new AmbienteAutenticacao();
        using var cliente = ambiente.Fabrica.CreateClient();
        var agora = DateTime.UtcNow;
        using var requisicao = CriarRequisicao(CriarToken(
            ambiente.ChavePrivada,
            emitidoEmUtc: agora.AddSeconds(-1),
            expiraEmUtc: agora.AddSeconds(301)));

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task TokenSemIatEhRejeitado()
    {
        using var ambiente = new AmbienteAutenticacao();
        using var cliente = ambiente.Fabrica.CreateClient();
        var agora = DateTime.UtcNow;
        var token = CriarToken(
            ambiente.ChavePrivada,
            emitidoEmUtc: agora.AddSeconds(-1),
            expiraEmUtc: agora.AddSeconds(120),
            incluirIat: false);
        using var requisicao = CriarRequisicao(token);

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task TokenComClaimsDeServicoDuplicadasEhRejeitado()
    {
        using var ambiente = new AmbienteAutenticacao();
        using var cliente = ambiente.Fabrica.CreateClient();
        using var requisicao = CriarRequisicao(CriarToken(ambiente.ChavePrivada, escopoDuplicado: true));

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task AssinaturaDeOutroParDeChavesEhRejeitada()
    {
        using var ambiente = new AmbienteAutenticacao();
        using var chaveNaoConfiavel = RSA.Create(2048);
        using var cliente = ambiente.Fabrica.CreateClient();
        using var requisicao = CriarRequisicao(CriarToken(chaveNaoConfiavel));

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    private static HttpRequestMessage CriarRequisicao(string token)
    {
        var requisicao = new HttpRequestMessage(HttpMethod.Get, "/_teste/autenticacao");
        requisicao.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return requisicao;
    }

    private static string CriarToken(
        RSA chave,
        string? emissor = null,
        string? audiencia = null,
        string? escopo = null,
        string? clienteId = null,
        string? kid = null,
        DateTime? emitidoEmUtc = null,
        DateTime? expiraEmUtc = null,
        bool incluirIat = true,
        bool escopoDuplicado = false)
    {
        var agora = DateTime.UtcNow;
        var inicio = emitidoEmUtc ?? agora.AddSeconds(-1);
        var fim = expiraEmUtc ?? agora.AddSeconds(120);
        var chaveAssinatura = new RsaSecurityKey(chave) { KeyId = kid ?? KidValido };
        var declaracoes = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, clienteId ?? ClientePermitido),
            new("scope", escopo ?? "perfis:criar")
        };
        if (incluirIat)
        {
            declaracoes.Add(new Claim(
                JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(inicio).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64));
        }

        if (escopoDuplicado)
        {
            declaracoes.Add(new Claim("scope", "outro:escopo"));
        }

        var token = new JwtSecurityToken(
            emissor ?? EmissorEsperado,
            audiencia ?? AudienciaEsperada,
            declaracoes,
            inicio,
            fim,
            new SigningCredentials(chaveAssinatura, SecurityAlgorithms.RsaSha256));
        token.Header["kid"] = kid ?? KidValido;
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class AmbienteAutenticacao : IDisposable
    {
        public AmbienteAutenticacao(bool jwksIndisponivel = false)
        {
            ChavePrivada = RSA.Create(2048);
            Chaves = new ConsultaChavesPublicasFalsa(CriarChave(ChavePrivada, KidValido), jwksIndisponivel);
            Fabrica = new FabricaApiTeste(Chaves);
        }

        public RSA ChavePrivada { get; }

        public ConsultaChavesPublicasFalsa Chaves { get; }

        public FabricaApiTeste Fabrica { get; }

        public void Dispose()
        {
            Fabrica.Dispose();
            ChavePrivada.Dispose();
        }
    }

    private static ChavePublicaRsa CriarChave(RSA chave, string identificador)
    {
        var parametros = chave.ExportParameters(includePrivateParameters: false);
        return new ChavePublicaRsa(
            identificador,
            CodificarBase64Url(parametros.Modulus!),
            CodificarBase64Url(parametros.Exponent!));
    }

    private static string CodificarBase64Url(byte[] valor) =>
        Convert.ToBase64String(valor).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class ConsultaChavesPublicasFalsa(ChavePublicaRsa chave, bool indisponivel) : IConsultaChavesPublicas
    {
        public int QuantidadeConsultas { get; private set; }

        public int QuantidadeAtualizacoesForcadas { get; private set; }

        public Task<Resultado<ConjuntoChavesPublicas>> ConsultarAsync(
            bool forcarAtualizacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeConsultas++;
            if (forcarAtualizacao)
            {
                QuantidadeAtualizacoesForcadas++;
            }

            if (indisponivel)
            {
                return Task.FromResult(Resultado<ConjuntoChavesPublicas>.CriarFalha(
                    new ErroAplicacao(
                        CategoriaErroAplicacao.FalhaTransitoria,
                        "JwksIndisponivel",
                        "As chaves públicas estão temporariamente indisponíveis.",
                        DateTimeOffset.UtcNow.AddSeconds(5))));
            }

            return Task.FromResult(Resultado<ConjuntoChavesPublicas>.CriarSucesso(
                new ConjuntoChavesPublicas([chave], DateTimeOffset.UtcNow.AddSeconds(60))));
        }
    }

    private sealed class FabricaApiTeste : WebApplicationFactory<Program>
    {
        private readonly IConsultaChavesPublicas _consulta;

        public FabricaApiTeste(IConsultaChavesPublicas consulta)
        {
            _consulta = consulta;
        }

        protected override void ConfigureWebHost(IWebHostBuilder construtor)
        {
            construtor.UseEnvironment("Development");
            construtor.UseSetting("ConnectionStrings:Usuarios", "Server=localhost;Port=3306;Database=usuarios_teste");
            construtor.UseSetting("AutenticacaoServico:Emissor", EmissorEsperado);
            construtor.UseSetting("AutenticacaoServico:Audiencia", AudienciaEsperada);
            construtor.UseSetting("AutenticacaoServico:ClienteId", ClientePermitido);
            construtor.UseSetting(
                "AutenticacaoServico:EnderecoJwks",
                "https://jwks-teste.invalid/.well-known/jwks.json");
            construtor.ConfigureAppConfiguration((_, configuracao) =>
                configuracao.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Usuarios"] = "Server=localhost;Port=3306;Database=usuarios_teste",
                    ["AutenticacaoServico:Emissor"] = EmissorEsperado,
                    ["AutenticacaoServico:Audiencia"] = AudienciaEsperada,
                    ["AutenticacaoServico:ClienteId"] = ClientePermitido,
                    ["AutenticacaoServico:EnderecoJwks"] = "https://jwks-teste.invalid/.well-known/jwks.json"
                }));
            construtor.ConfigureTestServices(servicos =>
            {
                servicos.RemoveAll<IConsultaChavesPublicas>();
                servicos.AddSingleton(_consulta);
                servicos.AddControllers()
                    .PartManager.ApplicationParts.Add(new AssemblyPart(typeof(ControladorTesteAutenticacao).Assembly));
            });
        }
    }

}

[ApiController]
[Route("_teste/autenticacao")]
[Authorize(Policy = ConfiguracaoAutenticacaoServico.PoliticaCriarPerfil)]
public sealed class ControladorTesteAutenticacao : ControllerBase
{
    [HttpGet]
    public IActionResult Obter() => NoContent();
}
