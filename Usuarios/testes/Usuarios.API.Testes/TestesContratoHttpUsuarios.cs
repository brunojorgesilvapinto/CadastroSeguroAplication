using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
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

public sealed class TestesContratoHttpUsuarios
{
    private const string Emissor = "Emissor-Contrato-Teste";
    private const string Audiencia = "Audiencia-Contrato-Teste";
    private const string Cliente = "cliente-contrato-teste";

    [Fact]
    public async Task CriacaoRetorna201SemCorpoERetransmissaoRetorna200SemCorpo()
    {
        using var ambiente = new AmbienteApi(ResultadoPersistenciaPerfil.Criado, ResultadoPersistenciaPerfil.RepeticaoIdempotente);
        using var cliente = ambiente.Fabrica.CreateClient();
        var identidadeId = Guid.NewGuid();
        var chave = Guid.NewGuid();

        using var primeira = await cliente.SendAsync(CriarRequisicao(ambiente, identidadeId, chave.ToString("D").ToUpperInvariant()));
        using var repeticao = await cliente.SendAsync(CriarRequisicao(ambiente, identidadeId, chave.ToString("D")));

        Assert.True(
            primeira.StatusCode == System.Net.HttpStatusCode.Created,
            $"Status: {(int)primeira.StatusCode}; JWKS consultado: {ambiente.ConsultaChaves.QuantidadeConsultas}; corpo: {await primeira.Content.ReadAsStringAsync()}");
        Assert.Empty(await primeira.Content.ReadAsByteArrayAsync());
        Assert.True(
            repeticao.StatusCode == System.Net.HttpStatusCode.OK,
            $"Status: {(int)repeticao.StatusCode}; JWKS consultado: {ambiente.ConsultaChaves.QuantidadeConsultas}; desafios: {string.Join(';', repeticao.Headers.WwwAuthenticate)}");
        Assert.Empty(await repeticao.Content.ReadAsByteArrayAsync());
        Assert.Equal(2, ambiente.Repositorio.QuantidadeChamadas);
        Assert.All(ambiente.Repositorio.Chaves, valor => Assert.Equal(chave, valor));
    }

    [Fact]
    public async Task ChaveAusenteOuMalformadaRetorna400()
    {
        using var ambiente = new AmbienteApi(ResultadoPersistenciaPerfil.Criado);
        using var cliente = ambiente.Fabrica.CreateClient();

        using var semChave = await cliente.SendAsync(CriarRequisicao(ambiente, Guid.NewGuid(), null));
        using var malformada = await cliente.SendAsync(CriarRequisicao(ambiente, Guid.NewGuid(), "chave-invalida"));

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, semChave.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, malformada.StatusCode);
        Assert.Equal(0, ambiente.Repositorio.QuantidadeChamadas);
    }

    [Fact]
    public async Task PropriedadesJsonExtrasOuComCasingDivergenteRetornam400()
    {
        using var ambiente = new AmbienteApi(ResultadoPersistenciaPerfil.Criado);
        using var cliente = ambiente.Fabrica.CreateClient();
        var identidadeId = Guid.NewGuid();
        var chave = Guid.NewGuid().ToString("D");

        using var extra = await cliente.SendAsync(CriarRequisicao(
            ambiente,
            identidadeId,
            chave,
            $"{{\"IdentidadeId\":\"{identidadeId:D}\",\"CampoExtra\":1}}"));
        using var casingDivergente = await cliente.SendAsync(CriarRequisicao(
            ambiente,
            identidadeId,
            chave,
            $"{{\"identidadeId\":\"{identidadeId:D}\"}}"));
        using var duplicada = await cliente.SendAsync(CriarRequisicao(
            ambiente,
            identidadeId,
            chave,
            $"{{\"IdentidadeId\":\"{identidadeId:D}\",\"IdentidadeId\":\"{Guid.NewGuid():D}\"}}"));

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, extra.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, casingDivergente.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, duplicada.StatusCode);
        Assert.Equal(0, ambiente.Repositorio.QuantidadeChamadas);
    }

    [Theory]
    [InlineData(ResultadoPersistenciaPerfil.Conflito, System.Net.HttpStatusCode.Conflict)]
    [InlineData(ResultadoPersistenciaPerfil.FalhaTransitoria, System.Net.HttpStatusCode.ServiceUnavailable)]
    public async Task ResultadoDeAplicacaoEhTraduzidoSemCorpoInterno(
        ResultadoPersistenciaPerfil resultadoPersistencia,
        System.Net.HttpStatusCode statusEsperado)
    {
        using var ambiente = new AmbienteApi(resultadoPersistencia);
        using var cliente = ambiente.Fabrica.CreateClient();

        using var resposta = await cliente.SendAsync(CriarRequisicao(
            ambiente,
            Guid.NewGuid(),
            Guid.NewGuid().ToString("D")));

        Assert.Equal(statusEsperado, resposta.StatusCode);
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("StackTrace", corpo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SELECT", corpo, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task OpenApiPublicaSomenteRotaDeCriacaoDaPrimeiraVersao()
    {
        using var ambiente = new AmbienteApi(ResultadoPersistenciaPerfil.Criado);
        using var cliente = ambiente.Fabrica.CreateClient();

        using var resposta = await cliente.GetAsync("/openapi/v1.json");
        var documento = await resposta.Content.ReadAsStringAsync();

        Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
        Assert.Contains("/api/v1/usuarios", documento, StringComparison.Ordinal);
        Assert.DoesNotContain("/api/v1/usuarios/{", documento, StringComparison.Ordinal);
    }

    private static HttpRequestMessage CriarRequisicao(
        AmbienteApi ambiente,
        Guid identidadeId,
        string? chave,
        string? corpo = null)
    {
        var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/v1/usuarios")
        {
            Content = new StringContent(
                corpo ?? $"{{\"IdentidadeId\":\"{identidadeId:D}\"}}",
                Encoding.UTF8,
                "application/json")
        };
        requisicao.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            CriarToken(ambiente.ChavePrivada));
        if (chave is not null)
        {
            requisicao.Headers.TryAddWithoutValidation("Idempotency-Key", chave);
        }

        return requisicao;
    }

    private static string CriarToken(RSA chave)
    {
        var agora = DateTime.UtcNow;
        var chaveAssinatura = new RsaSecurityKey(chave) { KeyId = "kid-contrato" };
        var declaracoes = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, Cliente),
            new Claim("scope", "perfis:criar"),
            new Claim(JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(agora).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64)
        };
        var token = new JwtSecurityToken(
            Emissor,
            Audiencia,
            declaracoes,
            agora.AddSeconds(-1),
            agora.AddSeconds(239),
            new SigningCredentials(chaveAssinatura, SecurityAlgorithms.RsaSha256));
        token.Header["kid"] = "kid-contrato";
        var serializador = new JwtSecurityTokenHandler();
        var valor = serializador.WriteToken(token);
        var lido = serializador.ReadJwtToken(valor);
        var emissao = DateTimeOffset.FromUnixTimeSeconds(long.Parse(
            lido.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Iat).Value,
            System.Globalization.CultureInfo.InvariantCulture));
        var expiracao = new DateTimeOffset(DateTime.SpecifyKind(lido.ValidTo, DateTimeKind.Utc));
        Assert.InRange((expiracao - emissao).TotalSeconds, 1, 300);
        var chavePublica = new RsaSecurityKey(chave.ExportParameters(includePrivateParameters: false))
        {
            KeyId = "kid-contrato"
        };
        serializador.ValidateToken(valor, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = Emissor,
            ValidateAudience = true,
            ValidAudience = Audiencia,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ClockSkew = TimeSpan.FromSeconds(60),
            IssuerSigningKey = chavePublica
        }, out _);
        return valor;
    }

    private sealed class AmbienteApi : IDisposable
    {
        public AmbienteApi(params ResultadoPersistenciaPerfil[] resultados)
        {
            ChavePrivada = RSA.Create(2048);
            var parametros = ChavePrivada.ExportParameters(false);
            var chavePublica = new ChavePublicaRsa(
                "kid-contrato",
                CodificarBase64Url(parametros.Modulus!),
                CodificarBase64Url(parametros.Exponent!));
            Repositorio = new RepositorioPerfisFalso(resultados);
            ConsultaChaves = new ConsultaChavesPublicasFalsa(chavePublica);
            Fabrica = new FabricaApiTeste(ConsultaChaves, Repositorio);
        }

        public RSA ChavePrivada { get; }

        public ConsultaChavesPublicasFalsa ConsultaChaves { get; }

        public RepositorioPerfisFalso Repositorio { get; }

        public FabricaApiTeste Fabrica { get; }

        public void Dispose()
        {
            Fabrica.Dispose();
            ChavePrivada.Dispose();
        }
    }

    private sealed class FabricaApiTeste : WebApplicationFactory<Program>
    {
        private readonly IConsultaChavesPublicas _consultaChaves;
        private readonly IRepositorioPerfis _repositorio;

        public FabricaApiTeste(IConsultaChavesPublicas consultaChaves, IRepositorioPerfis repositorio)
        {
            _consultaChaves = consultaChaves;
            _repositorio = repositorio;
        }

        protected override void ConfigureWebHost(IWebHostBuilder construtor)
        {
            construtor.UseEnvironment("Development");
            construtor.UseSetting("ConnectionStrings:Usuarios", "Server=localhost;Port=3306;Database=usuarios_teste");
            construtor.UseSetting("AutenticacaoServico:Emissor", Emissor);
            construtor.UseSetting("AutenticacaoServico:Audiencia", Audiencia);
            construtor.UseSetting("AutenticacaoServico:ClienteId", Cliente);
            construtor.UseSetting("AutenticacaoServico:EnderecoJwks", "https://jwks-contrato.invalid/.well-known/jwks.json");
            construtor.ConfigureAppConfiguration((_, configuracao) =>
                configuracao.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Usuarios"] = "Server=localhost;Port=3306;Database=usuarios_teste",
                    ["AutenticacaoServico:Emissor"] = Emissor,
                    ["AutenticacaoServico:Audiencia"] = Audiencia,
                    ["AutenticacaoServico:ClienteId"] = Cliente,
                    ["AutenticacaoServico:EnderecoJwks"] = "https://jwks-contrato.invalid/.well-known/jwks.json"
                }));
            construtor.ConfigureTestServices(servicos =>
            {
                servicos.RemoveAll<IConsultaChavesPublicas>();
                servicos.AddSingleton(_consultaChaves);
                servicos.RemoveAll<IRepositorioPerfis>();
                servicos.AddSingleton(_repositorio);
            });
        }
    }

    public sealed class ConsultaChavesPublicasFalsa(ChavePublicaRsa chave) : IConsultaChavesPublicas
    {
        public int QuantidadeConsultas { get; private set; }

        public Task<Resultado<ConjuntoChavesPublicas>> ConsultarAsync(
            bool forcarAtualizacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeConsultas++;
            return Task.FromResult(Resultado<ConjuntoChavesPublicas>.CriarSucesso(
                new ConjuntoChavesPublicas([chave], DateTimeOffset.UtcNow.AddSeconds(60))));
        }
    }

    public sealed class RepositorioPerfisFalso(params ResultadoPersistenciaPerfil[] resultados) : IRepositorioPerfis
    {
        private readonly Queue<ResultadoPersistenciaPerfil> _resultados = new(resultados);

        public int QuantidadeChamadas { get; private set; }

        public List<Guid> Chaves { get; } = [];

        public Task<ResultadoPersistenciaPerfil> CriarAtomicoAsync(
            Usuarios.Dominio.PerfilUsuario perfil,
            Guid identificadorOperacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeChamadas++;
            Chaves.Add(identificadorOperacao);
            return Task.FromResult(_resultados.Dequeue());
        }
    }

    private static string CodificarBase64Url(byte[] valor) =>
        Convert.ToBase64String(valor).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
