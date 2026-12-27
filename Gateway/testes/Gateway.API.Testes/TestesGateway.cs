using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Gateway.API;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gateway.API.Testes;

public sealed class TestesGateway : IAsyncLifetime
{
    private readonly ConcurrentQueue<RequisicaoCapturada> _requisicoes = new();
    private WebApplication _servidorDestino = null!;
    private WebApplicationFactory<Program> _fabricaGateway = null!;
    private HttpClient _cliente = null!;
    private Uri _enderecoDestino = null!;

    public async Task InitializeAsync()
    {
        var construtorDestino = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing"
        });
        construtorDestino.WebHost
            .UseKestrel()
            .UseUrls("http://127.0.0.1:0");

        _servidorDestino = construtorDestino.Build();
        _servidorDestino.Run(ReceberRequisicaoAsync);
        await _servidorDestino.StartAsync();

        var servidor = _servidorDestino.Services.GetRequiredService<IServer>();
        var enderecoPublico = servidor.Features.Get<IServerAddressesFeature>()!
            .Addresses
            .Single(endereco => endereco.StartsWith("http://", StringComparison.Ordinal));
        _enderecoDestino = new Uri(enderecoPublico, UriKind.Absolute);

        _fabricaGateway = CriarFabrica(_enderecoDestino);
        _cliente = _fabricaGateway.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
    }

    public async Task DisposeAsync()
    {
        _cliente.Dispose();
        await _fabricaGateway.DisposeAsync();
        await _servidorDestino.StopAsync();
        await _servidorDestino.DisposeAsync();
    }

    [Fact]
    public async Task EncaminhaAsCincoRotasAprovadasSemExigirTokenNaBorda()
    {
        using var cadastro = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/cadastros?modo=202&origem=cliente")
        {
            Content = new StringContent("{\"IdentificadorAcesso\":\"teste\",\"Senha\":\"valor-ficticio\"}", Encoding.UTF8, "application/json")
        };
        cadastro.Headers.Add("Idempotency-Key", "chave-teste-001");

        using var respostaCadastro = await _cliente.SendAsync(cadastro);
        var capturaCadastro = _requisicoes.Single(requisicao => requisicao.Path == "/api/v1/cadastros");

        Assert.Equal(HttpStatusCode.Accepted, respostaCadastro.StatusCode);
        Assert.Null(respostaCadastro.Headers.Location);
        Assert.Equal("POST", capturaCadastro.Method);
        Assert.Equal("?modo=202&origem=cliente", capturaCadastro.Query);
        Assert.Equal("chave-teste-001", capturaCadastro.IdempotencyKey);
        Assert.Equal("{\"IdentificadorAcesso\":\"teste\",\"Senha\":\"valor-ficticio\"}", capturaCadastro.Body);

        var identificador = Guid.NewGuid();
        using var consulta = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/cadastros/{identificador:D}/status?origem=cliente");
        consulta.Headers.Add("X-Segredo-Consulta", "segredo-ficticio");
        using var respostaConsulta = await _cliente.SendAsync(consulta);
        var capturaConsulta = _requisicoes.Single(requisicao => requisicao.Path.EndsWith("/status", StringComparison.Ordinal));

        Assert.Equal(HttpStatusCode.OK, respostaConsulta.StatusCode);
        Assert.Equal($"/api/v1/cadastros/{identificador:D}/status", capturaConsulta.Path);
        Assert.Equal("?origem=cliente", capturaConsulta.Query);
        Assert.Equal("segredo-ficticio", capturaConsulta.SegredoConsulta);

        using var autenticacao = CriarRequisicaoJson(HttpMethod.Post, "/api/v1/autenticacao", "{\"IdentificadorAcesso\":\"teste\",\"Senha\":\"ficticia\"}");
        using var respostaAutenticacao = await _cliente.SendAsync(autenticacao);
        Assert.Equal(HttpStatusCode.OK, respostaAutenticacao.StatusCode);

        using var renovacao = CriarRequisicaoJson(HttpMethod.Post, "/api/v1/autenticacao/renovar", "{\"TokenRenovacao\":\"token-ficticio\"}");
        renovacao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "token-ficticio");
        using var respostaRenovacao = await _cliente.SendAsync(renovacao);
        Assert.Equal(HttpStatusCode.OK, respostaRenovacao.StatusCode);
        Assert.Equal("Bearer token-ficticio", _requisicoes.Single(requisicao => requisicao.Path.EndsWith("/renovar", StringComparison.Ordinal)).Authorization);

        using var revogacao = CriarRequisicaoJson(HttpMethod.Post, "/api/v1/autenticacao/revogar", "{\"TokenRenovacao\":\"token-ficticio\"}");
        using var respostaRevogacao = await _cliente.SendAsync(revogacao);
        Assert.Equal(HttpStatusCode.NoContent, respostaRevogacao.StatusCode);

        Assert.Equal(5, _requisicoes.Count);
    }

    [Fact]
    public async Task RemoveLocationInternoNaResposta201DeCadastro()
    {
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cadastros")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };

        using var resposta = await _cliente.SendAsync(requisicao);

        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        Assert.Null(resposta.Headers.Location);
        Assert.Single(_requisicoes);
    }

    [Theory]
    [InlineData("POST", "/api/v1/usuarios", HttpStatusCode.NotFound)]
    [InlineData("GET", "/.well-known/jwks.json", HttpStatusCode.NotFound)]
    [InlineData("GET", "/api/v1/cadastros/non-guid/status", HttpStatusCode.NotFound)]
    [InlineData("GET", "/api/v1/autenticacao", HttpStatusCode.MethodNotAllowed)]
    [InlineData("POST", "/api/v1/autenticacao/fora-da-rota", HttpStatusCode.NotFound)]
    public async Task NaoEncaminhaRotasOuMetodosNaoAprovados(
        string metodo,
        string caminho,
        HttpStatusCode statusEsperado)
    {
        using var requisicao = new HttpRequestMessage(new HttpMethod(metodo), caminho);
        using var resposta = await _cliente.SendAsync(requisicao);

        Assert.Equal(statusEsperado, resposta.StatusCode);
        Assert.Empty(_requisicoes);
    }

    [Fact]
    public async Task SobrescreveForwardedHeadersEnviadosPorClienteNaoConfiavel()
    {
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/v1/autenticacao")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };
        requisicao.Headers.TryAddWithoutValidation("X-Forwarded-For", "198.51.100.99");
        requisicao.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");
        requisicao.Headers.TryAddWithoutValidation("X-Forwarded-Host", "host-forjado.example");

        using var resposta = await _cliente.SendAsync(requisicao);
        var captura = Assert.Single(_requisicoes);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.DoesNotContain("198.51.100.99", captura.ForwardedFor, StringComparison.Ordinal);
        Assert.DoesNotContain("host-forjado.example", captura.ForwardedHost, StringComparison.Ordinal);
        Assert.Equal("http", captura.ForwardedProto);
    }

    [Fact]
    public async Task ConfiguraSomentePeerExplicitamenteConfiavelParaForwardedHeaders()
    {
        using var fabrica = CriarFabrica(_enderecoDestino, proxyConfiavel: "127.0.0.1");
        using var cliente = fabrica.CreateClient();
        using var vitalidade = await cliente.GetAsync("/health/live");
        var opcoes = fabrica.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;

        Assert.Equal(HttpStatusCode.OK, vitalidade.StatusCode);
        Assert.Equal(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, opcoes.ForwardedHeaders);
        Assert.Equal(1, opcoes.ForwardLimit);
        Assert.True(opcoes.RequireHeaderSymmetry);
        Assert.Contains(IPAddress.Parse("127.0.0.1"), opcoes.KnownProxies);
        Assert.Empty(opcoes.KnownIPNetworks);
    }

    [Fact]
    public async Task VerificacoesDeSaudeNaoConsultamOCluster()
    {
        using var fabricaSemDestino = CriarFabrica(new Uri("http://127.0.0.1:1/", UriKind.Absolute));
        using var clienteSemDestino = fabricaSemDestino.CreateClient();

        using var vitalidade = await clienteSemDestino.GetAsync("/health/live");
        using var prontidao = await clienteSemDestino.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, vitalidade.StatusCode);
        Assert.Equal("{\"estado\":\"Saudavel\"}", await vitalidade.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, prontidao.StatusCode);
        Assert.Equal("{\"estado\":\"Saudavel\"}", await prontidao.Content.ReadAsStringAsync());
        Assert.Empty(_requisicoes);
    }

    [Fact]
    public async Task PreservaStatusEHeadersDeRepeticaoDoDestino()
    {
        using var requisicao = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/autenticacao?status=503")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };

        using var resposta = await _cliente.SendAsync(requisicao);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        Assert.Equal("9", resposta.Headers.RetryAfter?.Delta?.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Single(_requisicoes);
    }

    [Fact]
    public async Task TempoLimiteFalhaSemRepetirARequisicao()
    {
        using var fabrica = CriarFabrica(_enderecoDestino, "00:00:01");
        using var cliente = fabrica.CreateClient();
        using var requisicao = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/autenticacao?atrasoMs=4000")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(HttpStatusCode.GatewayTimeout, resposta.StatusCode);
        Assert.Single(_requisicoes);
        var corpoErro = await resposta.Content.ReadAsStringAsync();
        Assert.DoesNotContain(_enderecoDestino.Host, corpoErro, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FalhaDeConexaoRetornaBadGatewaySemExporDestino()
    {
        using var fabrica = CriarFabrica(new Uri("http://127.0.0.1:1/", UriKind.Absolute));
        using var cliente = fabrica.CreateClient();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/v1/autenticacao")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };

        using var resposta = await cliente.SendAsync(requisicao);
        var corpoErro = await resposta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadGateway, resposta.StatusCode);
        Assert.DoesNotContain("127.0.0.1:1", corpoErro, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CancelamentoDoClienteNaoRepeteARequisicaoEncaminhada()
    {
        using var requisicao = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/autenticacao?cancelar=true")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };
        using var cancelamento = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await _cliente.SendAsync(requisicao, cancelamento.Token));

        Assert.Single(_requisicoes);
    }

    [Fact]
    public async Task LogsNaoContemCorposTokensSegredosOuChavesIdempotentes()
    {
        using var provedor = new ProvedorRegistrosMemoria();
        using var fabrica = CriarFabrica(_enderecoDestino, provedorRegistros: provedor);
        using var cliente = fabrica.CreateClient();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cadastros")
        {
            Content = new StringContent("senha-sentinela-unica", Encoding.UTF8, "application/json")
        };
        requisicao.Headers.Add("Idempotency-Key", "idempotencia-sentinela-unica");
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "token-sentinela-unico");

        using var resposta = await cliente.SendAsync(requisicao);
        var registros = string.Join(Environment.NewLine, provedor.Registros);

        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        Assert.Contains("[MiddlewareRegistroRequisicoes.InvokeAsync]", registros, StringComparison.Ordinal);
        Assert.DoesNotContain("senha-sentinela-unica", registros, StringComparison.Ordinal);
        Assert.DoesNotContain("idempotencia-sentinela-unica", registros, StringComparison.Ordinal);
        Assert.DoesNotContain("token-sentinela-unico", registros, StringComparison.Ordinal);
        Assert.DoesNotContain("/api/v1/cadastros", registros, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PropagaTraceparentW3CSemCriarHeaderProprio()
    {
        const string traceId = "4bf92f3577b34da6a3ce929d0e0e4736";
        const string traceparent = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/v1/autenticacao")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };
        requisicao.Headers.TryAddWithoutValidation("traceparent", traceparent);

        using var resposta = await _cliente.SendAsync(requisicao);
        var captura = Assert.Single(_requisicoes);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.StartsWith($"00-{traceId}-", captura.Traceparent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("X-Correlation-ID", captura.Headers.Keys, StringComparer.OrdinalIgnoreCase);
    }

    private WebApplicationFactory<Program> CriarFabrica(
        Uri enderecoDestino,
        string tempoLimite = "00:00:05",
        ProvedorRegistrosMemoria? provedorRegistros = null,
        string? proxyConfiavel = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(construtor =>
        {
            construtor.UseEnvironment("Testing");
            construtor.UseSetting("AllowedHosts", "localhost;127.0.0.1");
            construtor.UseSetting(
                "ReverseProxy:Clusters:identidade:Destinations:identidade:Address",
                enderecoDestino.AbsoluteUri);
            construtor.UseSetting(
                "ReverseProxy:Clusters:identidade:HttpRequest:ActivityTimeout",
                tempoLimite);
            if (!string.IsNullOrWhiteSpace(proxyConfiavel))
            {
                construtor.UseSetting("Proxies:EnderecosConfiaveis:0", proxyConfiavel);
            }

            construtor.ConfigureAppConfiguration((_, configuracao) =>
            {
                var valores = new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "localhost;127.0.0.1",
                    ["ReverseProxy:Clusters:identidade:Destinations:identidade:Address"] = enderecoDestino.AbsoluteUri,
                    ["ReverseProxy:Clusters:identidade:HttpRequest:ActivityTimeout"] = tempoLimite
                };
                if (!string.IsNullOrWhiteSpace(proxyConfiavel))
                {
                    valores["Proxies:EnderecosConfiaveis:0"] = proxyConfiavel;
                }

                configuracao.AddInMemoryCollection(valores);
            });

            if (provedorRegistros is not null)
            {
                construtor.ConfigureLogging(registros =>
                {
                    registros.ClearProviders();
                    registros.AddProvider(provedorRegistros);
                });
            }
        });

    private static HttpRequestMessage CriarRequisicaoJson(HttpMethod metodo, string caminho, string corpo) =>
        new(metodo, caminho)
        {
            Content = new StringContent(corpo, Encoding.UTF8, "application/json")
        };

    private async Task ReceberRequisicaoAsync(HttpContext contexto)
    {
        var leitor = new StreamReader(contexto.Request.Body, Encoding.UTF8, leaveOpen: true);
        var corpo = await leitor.ReadToEndAsync(contexto.RequestAborted);
        var cabecalhos = contexto.Request.Headers.ToDictionary(
            cabecalho => cabecalho.Key,
            cabecalho => cabecalho.Value.ToString(),
            StringComparer.OrdinalIgnoreCase);

        _requisicoes.Enqueue(new RequisicaoCapturada(
            contexto.Request.Method,
            contexto.Request.Path.Value ?? string.Empty,
            contexto.Request.QueryString.Value ?? string.Empty,
            corpo,
            cabecalhos));

        if (contexto.Request.Query.ContainsKey("cancelar"))
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), contexto.RequestAborted);
            }
            catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
            {
                return;
            }

            return;
        }

        if (int.TryParse(contexto.Request.Query["atrasoMs"], out var atrasoMs) && atrasoMs > 0)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(atrasoMs), contexto.RequestAborted);
            }
            catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
            {
                return;
            }
        }

        contexto.Response.StatusCode = int.TryParse(contexto.Request.Query["status"], out var statusSolicitado)
            ? statusSolicitado
            : contexto.Request.Path.Value switch
        {
            "/api/v1/cadastros" when contexto.Request.Query["modo"] == "202" => StatusCodes.Status202Accepted,
            "/api/v1/cadastros" => StatusCodes.Status201Created,
            "/api/v1/autenticacao/revogar" => StatusCodes.Status204NoContent,
            _ => StatusCodes.Status200OK
        };

        if (contexto.Request.Path.Value == "/api/v1/cadastros")
        {
            contexto.Response.Headers.Location = "http://identidade-api:80/api/v1/cadastros/00000000-0000-0000-0000-000000000001/status";
        }

        if (contexto.Response.StatusCode == StatusCodes.Status503ServiceUnavailable)
        {
            contexto.Response.Headers.RetryAfter = "9";
        }

        if (contexto.Response.StatusCode != StatusCodes.Status204NoContent)
        {
            contexto.Response.ContentType = "text/plain; charset=utf-8";
            await contexto.Response.WriteAsync("resposta-do-destino-simulado", contexto.RequestAborted);
        }
    }

    private sealed record RequisicaoCapturada(
        string Method,
        string Path,
        string Query,
        string Body,
        IReadOnlyDictionary<string, string> Headers)
    {
        public string IdempotencyKey => ValorCabecalho("Idempotency-Key");
        public string SegredoConsulta => ValorCabecalho("X-Segredo-Consulta");
        public string Authorization => ValorCabecalho("Authorization");
        public string ForwardedFor => ValorCabecalho("X-Forwarded-For");
        public string ForwardedHost => ValorCabecalho("X-Forwarded-Host");
        public string ForwardedProto => ValorCabecalho("X-Forwarded-Proto");
        public string Traceparent => ValorCabecalho("traceparent");

        private string ValorCabecalho(string nome) =>
            Headers.TryGetValue(nome, out var valor) ? valor : string.Empty;
    }

    private sealed class ProvedorRegistrosMemoria : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _registros = new();

        public IReadOnlyCollection<string> Registros => _registros.ToArray();

        public ILogger CreateLogger(string categoria) => new RegistradorMemoria(_registros);

        public void Dispose()
        {
        }
    }

    private sealed class RegistradorMemoria : ILogger
    {
        private readonly ConcurrentQueue<string> _registros;

        public RegistradorMemoria(ConcurrentQueue<string> registros) => _registros = registros;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            _registros.Enqueue(formatter(state, exception));
        }
    }
}
