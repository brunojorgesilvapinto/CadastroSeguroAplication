using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Usuarios.API.Configuracao;
using Usuarios.Aplicacao;
using Usuarios.Aplicacao.Contratos;
using Usuarios.Aplicacao.Modelos;
using Usuarios.Infraestrutura.Persistencia;

namespace Usuarios.API.Testes;

[Collection(ColecaoTestesApiMysql.Nome)]
public sealed class TestesIntegracaoHttpMySql
{
    private const string Emissor = "Emissor-Integracao-Teste";
    private const string Audiencia = "Audiencia-Integracao-Teste";
    private const string Cliente = "identidade-integrada-teste";
    private const string Kid = "kid-integracao";

    private readonly BancoMysqlApiIntegrado _banco;

    public TestesIntegracaoHttpMySql(BancoMysqlApiIntegrado banco)
    {
        _banco = banco;
    }

    [Fact]
    public async Task ContratoHttpRepeteOperacaoSemDuplicarAposRespostaPerdida()
    {
        await PrepararBancoAsync();
        using var chave = RSA.Create(2048);
        using var fabrica = CriarFabricaApi(chave);
        using var cliente = fabrica.CreateClient();
        var identidadeId = Guid.NewGuid();
        var chaveOperacao = Guid.NewGuid();

        using (var primeira = await EnviarCriacao(cliente, chave, identidadeId, chaveOperacao))
        {
            Assert.True(primeira.StatusCode == System.Net.HttpStatusCode.Created,
                $"Status {(int)primeira.StatusCode}; autenticação: {string.Join(" | ", fabrica.MensagensAutenticacao)}");
            Assert.Empty(await primeira.Content.ReadAsByteArrayAsync());
        }

        using (var repeticao = await EnviarCriacao(cliente, chave, identidadeId, chaveOperacao))
        {
            Assert.Equal(System.Net.HttpStatusCode.OK, repeticao.StatusCode);
            Assert.Empty(await repeticao.Content.ReadAsByteArrayAsync());
        }

        await using var contexto = CriarContexto();
        Assert.Equal(1, await contexto.Perfis.CountAsync());
        Assert.Equal(1, await contexto.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS `Value` FROM `OperacoesIdempotencia`")
            .SingleAsync());
    }

    [Fact]
    public async Task ConflitosIdempotentesEDeUnicidadeRetornam409ComMySqlReal()
    {
        await PrepararBancoAsync();
        using var chave = RSA.Create(2048);
        using var fabrica = CriarFabricaApi(chave);
        using var cliente = fabrica.CreateClient();
        var identidadeId = Guid.NewGuid();
        var chaveOperacao = Guid.NewGuid();

        using var criado = await EnviarCriacao(cliente, chave, identidadeId, chaveOperacao);
        using var chaveComOutroConteudo = await EnviarCriacao(cliente, chave, Guid.NewGuid(), chaveOperacao);
        using var outraChave = await EnviarCriacao(cliente, chave, identidadeId, Guid.NewGuid());

        Assert.True(criado.StatusCode == System.Net.HttpStatusCode.Created,
            $"Status {(int)criado.StatusCode}; autenticação: {string.Join(" | ", fabrica.MensagensAutenticacao)}");
        Assert.Equal(System.Net.HttpStatusCode.Conflict, chaveComOutroConteudo.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, outraChave.StatusCode);

        await using var contexto = CriarContexto();
        Assert.Equal(1, await contexto.Perfis.CountAsync());
        Assert.Equal(1, await contexto.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS `Value` FROM `OperacoesIdempotencia`")
            .SingleAsync());
    }

    [Fact]
    public async Task DuasRequisicoesHttpConcorrentesComMesmaChaveCriamUmaUnicaLinha()
    {
        await PrepararBancoAsync();
        using var chave = RSA.Create(2048);
        using var fabrica = CriarFabricaApi(chave);
        using var cliente = fabrica.CreateClient();
        var identidadeId = Guid.NewGuid();
        var chaveOperacao = Guid.NewGuid();

        using var requisicaoUm = CriarRequisicao(chave, identidadeId, chaveOperacao);
        using var requisicaoDois = CriarRequisicao(chave, identidadeId, chaveOperacao);
        var respostas = await Task.WhenAll(
            cliente.SendAsync(requisicaoUm),
            cliente.SendAsync(requisicaoDois));
        try
        {
            Assert.Single(respostas, resposta => resposta.StatusCode == System.Net.HttpStatusCode.Created);
            Assert.Single(respostas, resposta => resposta.StatusCode == System.Net.HttpStatusCode.OK);
        }
        finally
        {
            foreach (var resposta in respostas)
            {
                resposta.Dispose();
            }
        }

        await using var contexto = CriarContexto();
        Assert.Equal(1, await contexto.Perfis.CountAsync());
        Assert.Equal(1, await contexto.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS `Value` FROM `OperacoesIdempotencia`")
            .SingleAsync());
    }

    [Fact]
    public async Task RespostaNaoContemCorpoEChaveCanonicaEhPersistida()
    {
        await PrepararBancoAsync();
        using var chave = RSA.Create(2048);
        using var fabrica = CriarFabricaApi(chave);
        using var cliente = fabrica.CreateClient();
        var identidadeId = Guid.NewGuid();
        var chaveOperacao = Guid.NewGuid();

        using var resposta = await EnviarCriacao(cliente, chave, identidadeId, chaveOperacao);

        Assert.Equal(System.Net.HttpStatusCode.Created, resposta.StatusCode);
        Assert.Empty(await resposta.Content.ReadAsByteArrayAsync());
        await using var contexto = CriarContexto();
        Assert.Equal(identidadeId, (await contexto.Perfis.SingleAsync()).IdentidadeId);
        Assert.Equal(chaveOperacao, await contexto.Database
            .SqlQueryRaw<Guid>("SELECT `IdentificadorOperacao` AS `Value` FROM `OperacoesIdempotencia`")
            .SingleAsync());
    }

    private async Task PrepararBancoAsync()
    {
        await using var contexto = CriarContexto();
        await contexto.Database.EnsureDeletedAsync();
        await contexto.Database.MigrateAsync();
    }

    private ContextoUsuarios CriarContexto()
    {
        var opcoes = new DbContextOptionsBuilder<ContextoUsuarios>()
            .UseMySQL(_banco.CadeiaConexao)
            .Options;
        return new ContextoUsuarios(opcoes);
    }

    private FabricaApiIntegrada CriarFabricaApi(RSA chave)
    {
        var parametros = chave.ExportParameters(false);
        var jwks = new ConjuntoChavesPublicas(
            [new ChavePublicaRsa(Kid, CodificarBase64Url(parametros.Modulus!), CodificarBase64Url(parametros.Exponent!))],
            DateTimeOffset.UtcNow.AddSeconds(60));
        return new FabricaApiIntegrada(_banco.CadeiaConexao, jwks);
    }

    private static async Task<HttpResponseMessage> EnviarCriacao(
        HttpClient cliente,
        RSA chave,
        Guid identidadeId,
        Guid identificadorOperacao)
    {
        using var requisicao = CriarRequisicao(chave, identidadeId, identificadorOperacao);
        return await cliente.SendAsync(requisicao);
    }

    private static HttpRequestMessage CriarRequisicao(RSA chave, Guid identidadeId, Guid identificadorOperacao)
    {
        var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/v1/usuarios")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { IdentidadeId = identidadeId }),
                Encoding.UTF8,
                "application/json")
        };
        requisicao.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            CriarToken(chave));
        requisicao.Headers.Add("Idempotency-Key", identificadorOperacao.ToString("D"));
        return requisicao;
    }

    private static string CriarToken(RSA chave)
    {
        var agora = DateTime.UtcNow;
        var emissao = agora.AddSeconds(-10);
        var fabricaCriptografia = new CryptoProviderFactory { CacheSignatureProviders = false };
        using var chavePrivadaEmissao = RSA.Create();
        chavePrivadaEmissao.ImportParameters(chave.ExportParameters(includePrivateParameters: true));
        var chaveAssinatura = new RsaSecurityKey(chavePrivadaEmissao)
        {
            KeyId = Kid,
            CryptoProviderFactory = fabricaCriptografia
        };
        var declaracoes = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, Cliente),
            new Claim("scope", "perfis:criar"),
            new Claim(JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(emissao).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64)
        };
        var token = new JwtSecurityToken(
            Emissor,
            Audiencia,
            declaracoes,
            emissao,
            agora.AddSeconds(250),
            new SigningCredentials(chaveAssinatura, SecurityAlgorithms.RsaSha256)
            {
                CryptoProviderFactory = fabricaCriptografia
            });
        token.Header["kid"] = Kid;
        var leitor = new JwtSecurityTokenHandler();
        var valor = leitor.WriteToken(token);
        using var chavePublica = RSA.Create();
        chavePublica.ImportParameters(chave.ExportParameters(includePrivateParameters: false));
        var fabricaValidacao = new CryptoProviderFactory { CacheSignatureProviders = false };
        leitor.ValidateToken(valor, new TokenValidationParameters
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
            IssuerSigningKey = new RsaSecurityKey(chavePublica)
            {
                KeyId = Kid,
                CryptoProviderFactory = fabricaValidacao
            },
            CryptoProviderFactory = fabricaValidacao
        }, out _);
        return valor;
    }

    private static string CodificarBase64Url(byte[] valor) =>
        Convert.ToBase64String(valor).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class FabricaApiIntegrada(string cadeiaConexao, ConjuntoChavesPublicas chaves)
        : WebApplicationFactory<Program>
    {
        public ConcurrentQueue<string> MensagensAutenticacao { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder construtor)
        {
            construtor.UseEnvironment("Development");
            construtor.UseSetting("ConnectionStrings:Usuarios", cadeiaConexao);
            construtor.UseSetting("AutenticacaoServico:Emissor", Emissor);
            construtor.UseSetting("AutenticacaoServico:Audiencia", Audiencia);
            construtor.UseSetting("AutenticacaoServico:ClienteId", Cliente);
            construtor.UseSetting("AutenticacaoServico:EnderecoJwks", "https://jwks-integracao.invalid/.well-known/jwks.json");
            construtor.ConfigureAppConfiguration((_, configuracao) =>
                configuracao.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Usuarios"] = cadeiaConexao,
                    ["AutenticacaoServico:Emissor"] = Emissor,
                    ["AutenticacaoServico:Audiencia"] = Audiencia,
                    ["AutenticacaoServico:ClienteId"] = Cliente,
                    ["AutenticacaoServico:EnderecoJwks"] = "https://jwks-integracao.invalid/.well-known/jwks.json"
                }));
            construtor.ConfigureTestServices(servicos =>
            {
                servicos.RemoveAll<IConsultaChavesPublicas>();
                servicos.AddSingleton<IConsultaChavesPublicas>(new ConsultaChavesPublicasIntegrada(chaves));
            });
            construtor.ConfigureLogging(registros => registros.AddProvider(new ProvedorRegistroAutenticacao(MensagensAutenticacao)));
        }
    }

    private sealed class ProvedorRegistroAutenticacao(ConcurrentQueue<string> mensagens) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoria) => new RegistroAutenticacao(categoria, mensagens);

        public void Dispose()
        {
        }
    }

    private sealed class RegistroAutenticacao(string categoria, ConcurrentQueue<string> mensagens) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel) && categoria.Contains("ManipuladorAutenticacaoServico", StringComparison.Ordinal))
            {
                mensagens.Enqueue(formatter(state, exception));
            }
        }
    }

    private sealed class ConsultaChavesPublicasIntegrada(ConjuntoChavesPublicas chaves) : IConsultaChavesPublicas
    {
        public Task<Resultado<ConjuntoChavesPublicas>> ConsultarAsync(
            bool forcarAtualizacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            return Task.FromResult(Resultado<ConjuntoChavesPublicas>.CriarSucesso(chaves));
        }
    }
}
