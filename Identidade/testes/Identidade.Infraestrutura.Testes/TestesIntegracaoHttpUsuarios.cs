using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Infraestrutura;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace Identidade.Infraestrutura.Testes;

public sealed class TestesIntegracaoHttpUsuarios
{
    [Fact]
    public async Task EmissorProduzAccessTokenRs256ERefreshTokenAleatorio()
    {
        using var ambiente = CriarAmbiente();
        using var escopo = ambiente.Servicos.CreateScope();
        var identificadorIdentidade = Guid.NewGuid();

        var resultado = await escopo.ServiceProvider.GetRequiredService<IEmissorTokens>()
            .Emitir(identificadorIdentidade, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        var tokens = resultado.Valor!;
        Assert.NotEqual(tokens.TokenAcesso, tokens.TokenRenovacao);
        Assert.Equal(64, tokens.TokenRenovacao.Length);
        Assert.InRange(
            (tokens.ExpiraTokenRenovacaoEm - tokens.ExpiraTokenAcessoEm).TotalDays,
            6.9,
            7.1);

        var leitor = new JwtSecurityTokenHandler();
        var jwt = leitor.ReadJwtToken(tokens.TokenAcesso);
        Assert.Equal("RS256", jwt.Header.Alg);
        Assert.Equal("chave-acesso-teste", jwt.Header.Kid);
        Assert.Equal("Identidade-Testes", jwt.Issuer);
        Assert.Contains("AplicacaoCadastro-Testes", jwt.Audiences);
        Assert.Equal(identificadorIdentidade.ToString("D"),
            jwt.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Sub).Value);

        using var chavePublica = RSA.Create();
        chavePublica.ImportFromPem(File.ReadAllText(ambiente.CaminhoChavePublicaTokenAcesso));
        leitor.ValidateToken(tokens.TokenAcesso, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "Identidade-Testes",
            ValidateAudience = true,
            ValidAudience = "AplicacaoCadastro-Testes",
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(1),
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new RsaSecurityKey(chavePublica) { KeyId = "chave-acesso-teste" },
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256]
        }, out _);
    }

    [Fact]
    public async Task CriacaoEnviaSomenteIdentificadorEAssinaTokenDeServicoRs256()
    {
        using var ambiente = CriarAmbiente();
        using var escopo = ambiente.Servicos.CreateScope();
        var integracao = escopo.ServiceProvider.GetRequiredService<IIntegracaoHttpUsuarios>();
        var identificadorIdentidade = Guid.NewGuid();
        var identificadorOperacao = Guid.NewGuid();

        var resultado = await integracao.CriarPerfil(
            new SolicitacaoCriacaoPerfil(identificadorIdentidade, identificadorOperacao),
            CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.True(ambiente.Manipulador.QuantidadeChamadas == 1);
        Assert.Equal(HttpMethod.Post, ambiente.Manipulador.Metodo);
        Assert.Equal("https://usuarios-teste.invalid/api/v1/usuarios", ambiente.Manipulador.Endereco);
        Assert.Equal(identificadorOperacao.ToString("D"), ambiente.Manipulador.ChaveIdempotencia);

        using var corpo = JsonDocument.Parse(ambiente.Manipulador.Corpo!);
        Assert.Equal(identificadorIdentidade.ToString(), corpo.RootElement.GetProperty("IdentidadeId").GetString());
        Assert.Single(corpo.RootElement.EnumerateObject());
        Assert.DoesNotContain("Senha", ambiente.Manipulador.Corpo, StringComparison.Ordinal);
        Assert.DoesNotContain("HashSenha", ambiente.Manipulador.Corpo, StringComparison.Ordinal);

        var token = ambiente.Manipulador.TokenBearer!;
        var leitorJwt = new JwtSecurityTokenHandler();
        var jwt = leitorJwt.ReadJwtToken(token);
        Assert.Equal(SecurityAlgorithms.RsaSha256, jwt.Header.Alg);
        Assert.Equal("chave-ativa-teste", jwt.Header.Kid);
        Assert.Equal("Identidade-Testes", jwt.Issuer);
        Assert.Contains("Usuarios-Testes", jwt.Audiences);
        Assert.Equal("identidade", jwt.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Sub).Value);
        Assert.Equal("perfis:criar", jwt.Claims.Single(claim => claim.Type == "scope").Value);
        Assert.InRange((jwt.ValidTo - DateTime.UtcNow).TotalSeconds, 1, 300);

        using var chavePublica = RSA.Create();
        chavePublica.ImportFromPem(File.ReadAllText(ambiente.CaminhoChavePublica));
        leitorJwt.ValidateToken(token, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "Identidade-Testes",
            ValidateAudience = true,
            ValidAudience = "Usuarios-Testes",
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(1),
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new RsaSecurityKey(chavePublica) { KeyId = "chave-ativa-teste" },
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256]
        }, out _);
    }

    [Fact]
    public async Task RespostasHttpSaoClassificadasERetryAfterEhPropagado()
    {
        using var ambiente = CriarAmbiente();
        using var escopo = ambiente.Servicos.CreateScope();
        var integracao = escopo.ServiceProvider.GetRequiredService<IIntegracaoHttpUsuarios>();
        var solicitacao = new SolicitacaoCriacaoPerfil(Guid.NewGuid(), Guid.NewGuid());

        ambiente.Manipulador.CodigoResposta = HttpStatusCode.OK;
        Assert.True((await integracao.CriarPerfil(solicitacao, CancellationToken.None)).Sucesso);

        ambiente.Manipulador.CodigoResposta = HttpStatusCode.BadRequest;
        var erroValidacao = Assert.Single(
            (await integracao.CriarPerfil(solicitacao, CancellationToken.None)).Erros);
        Assert.True(erroValidacao.Categoria == CategoriaErroAplicacao.Validacao,
            ambiente.Eventos.ExcecaoRegistrada?.ToString());

        ambiente.Manipulador.CodigoResposta = HttpStatusCode.Conflict;
        Assert.Equal(CategoriaErroAplicacao.Conflito,
            Assert.Single((await integracao.CriarPerfil(solicitacao, CancellationToken.None)).Erros).Categoria);

        ambiente.Manipulador.CodigoResposta = HttpStatusCode.TooManyRequests;
        ambiente.Manipulador.RetryAfter = TimeSpan.FromSeconds(25);
        var respostaLimitada = await integracao.CriarPerfil(solicitacao, CancellationToken.None);
        var erroLimitacao = Assert.Single(respostaLimitada.Erros);
        Assert.Equal(CategoriaErroAplicacao.FalhaTransitoria, erroLimitacao.Categoria);
        Assert.NotNull(erroLimitacao.TentarNovamenteEmUtc);
        Assert.InRange(
            (erroLimitacao.TentarNovamenteEmUtc.Value - DateTimeOffset.UtcNow).TotalSeconds,
            20,
            25);

        ambiente.Manipulador.RetryAfter = null;
        ambiente.Manipulador.CodigoResposta = HttpStatusCode.ServiceUnavailable;
        var erroIndisponibilidade = Assert.Single(
            (await integracao.CriarPerfil(solicitacao, CancellationToken.None)).Erros);
        Assert.True(erroIndisponibilidade.Categoria == CategoriaErroAplicacao.FalhaTransitoria,
            ambiente.Eventos.ExcecaoRegistrada?.ToString());

        ambiente.Manipulador.CodigoResposta = HttpStatusCode.Forbidden;
        Assert.Equal(CategoriaErroAplicacao.FalhaPermanente,
            Assert.Single((await integracao.CriarPerfil(solicitacao, CancellationToken.None)).Erros).Categoria);
    }

    [Fact]
    public async Task FalhasDeConexaoETempoLimiteSaoTransitariasECancelamentoDoClienteEhPropagado()
    {
        using var ambiente = CriarAmbiente();
        using var escopo = ambiente.Servicos.CreateScope();
        var integracao = escopo.ServiceProvider.GetRequiredService<IIntegracaoHttpUsuarios>();
        var solicitacao = new SolicitacaoCriacaoPerfil(Guid.NewGuid(), Guid.NewGuid());

        ambiente.Manipulador.ExcecaoEnvio = new HttpRequestException("Falha simulada de conexão.");
        var erroConexao = Assert.Single(
            (await integracao.CriarPerfil(solicitacao, CancellationToken.None)).Erros);
        Assert.True(erroConexao.Categoria == CategoriaErroAplicacao.FalhaTransitoria,
            ambiente.Eventos.ExcecaoRegistrada?.ToString());

        ambiente.Manipulador.ExcecaoEnvio = new OperationCanceledException("Timeout simulado.");
        Assert.Equal(CategoriaErroAplicacao.FalhaTransitoria,
            Assert.Single((await integracao.CriarPerfil(solicitacao, CancellationToken.None)).Erros).Categoria);

        using var cancelamento = new CancellationTokenSource();
        cancelamento.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => integracao.CriarPerfil(solicitacao, cancelamento.Token));
    }

    [Theory]
    [InlineData("Development", "http://localhost:7123", true, true)]
    [InlineData("Development", "https://usuarios-teste.invalid", false, true)]
    [InlineData("Production", "https://usuarios-teste.invalid", false, true)]
    [InlineData("Production", "http://usuarios-teste.invalid", true, false)]
    [InlineData("Development", "http://usuarios-teste.invalid", true, false)]
    [InlineData("Development", "texto-invalido", true, false)]
    public async Task IntegracaoValidaEsquemaAntesDeEnviarTokenBearer(
        string ambienteExecucao,
        string enderecoBase,
        bool permitirHttpLocal,
        bool deveEnviar)
    {
        using var ambiente = CriarAmbiente(enderecoBase, ambienteExecucao, permitirHttpLocal);
        using var escopo = ambiente.Servicos.CreateScope();
        if (!deveEnviar)
        {
            Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(
                () => escopo.ServiceProvider.GetRequiredService<IIntegracaoHttpUsuarios>());
            Assert.Equal(0, ambiente.Manipulador.QuantidadeChamadas);
            Assert.Null(ambiente.Manipulador.TokenBearer);
            return;
        }

        var integracao = escopo.ServiceProvider.GetRequiredService<IIntegracaoHttpUsuarios>();

        var resultado = await integracao.CriarPerfil(
            new SolicitacaoCriacaoPerfil(Guid.NewGuid(), Guid.NewGuid()),
            CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(1, ambiente.Manipulador.QuantidadeChamadas);
        Assert.NotNull(ambiente.Manipulador.TokenBearer);
    }

    private static AmbienteIntegracao CriarAmbiente(
        string? enderecoBase = "https://usuarios-teste.invalid",
        string ambienteExecucao = "Development",
        bool permitirHttpLocal = false)
    {
        var diretorio = Path.Combine(Path.GetTempPath(), "Identidade.Http.Testes", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(diretorio);

        try
        {
            var caminhoCertificadoDados = Path.Combine(diretorio, "certificado-dados.pfx");
            var senhaCertificado = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            using (var chaveCertificado = RSA.Create(2048))
            {
                var requisicao = new CertificateRequest(
                    "CN=Identidade HTTP Testes",
                    chaveCertificado,
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pkcs1);
                using var certificado = requisicao.CreateSelfSigned(
                    DateTimeOffset.UtcNow.AddDays(-1),
                    DateTimeOffset.UtcNow.AddDays(30));
                File.WriteAllBytes(
                    caminhoCertificadoDados,
                    certificado.Export(X509ContentType.Pkcs12, senhaCertificado));
            }

            var caminhoPrivado = Path.Combine(diretorio, "chave-privada.pem");
            var caminhoPublico = Path.Combine(diretorio, "chave-publica.pem");
            using (var chaveJwt = RSA.Create(2048))
            {
                File.WriteAllText(caminhoPrivado, chaveJwt.ExportPkcs8PrivateKeyPem());
                File.WriteAllText(caminhoPublico, chaveJwt.ExportSubjectPublicKeyInfoPem());
            }

            var caminhoPrivadoAcesso = Path.Combine(diretorio, "chave-acesso-privada.pem");
            var caminhoPublicoAcesso = Path.Combine(diretorio, "chave-acesso-publica.pem");
            using (var chaveAcesso = RSA.Create(2048))
            {
                File.WriteAllText(caminhoPrivadoAcesso, chaveAcesso.ExportPkcs8PrivateKeyPem());
                File.WriteAllText(caminhoPublicoAcesso, chaveAcesso.ExportSubjectPublicKeyInfoPem());
            }

            var configuracao = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Identidade"] = "Server=localhost;Port=3306;Database=identidade",
                    ["Seguranca:ImpressaoDigital:ChaveBase64"] =
                        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                    ["ProtecaoDados:NomeAplicacao"] = "Identidade.Testes",
                    ["ProtecaoDados:Certificado:Caminho"] = caminhoCertificadoDados,
                    ["ProtecaoDados:Certificado:Senha"] = senhaCertificado,
                    ["ProtecaoDados:DiretorioChavesLocal"] = Path.Combine(diretorio, "keyring"),
                    ["Usuarios:EnderecoBase"] = enderecoBase,
                    ["Usuarios:PermitirHttpLocal"] = permitirHttpLocal.ToString(),
                    ["Usuarios:TempoLimiteSegundos"] = "10",
                    ["Usuarios:Autenticacao:Emissor"] = "Identidade-Testes",
                    ["Usuarios:Autenticacao:Audiencia"] = "Usuarios-Testes",
                    ["Usuarios:Autenticacao:ClienteId"] = "identidade",
                    ["Usuarios:Autenticacao:DuracaoTokenSegundos"] = "300",
                    ["Usuarios:Autenticacao:ChavePrivada:CaminhoArquivo"] = caminhoPrivado,
                    ["Usuarios:Autenticacao:ChavePrivada:Kid"] = "chave-ativa-teste",
                    ["Autenticacao:TokenAcesso:Emissor"] = "Identidade-Testes",
                    ["Autenticacao:TokenAcesso:Audiencia"] = "AplicacaoCadastro-Testes",
                    ["Autenticacao:TokenAcesso:DuracaoSegundos"] = "900",
                    ["Autenticacao:TokenAcesso:ChavePrivada:CaminhoArquivo"] = caminhoPrivadoAcesso,
                    ["Autenticacao:TokenAcesso:ChavePrivada:Kid"] = "chave-acesso-teste",
                    ["Autenticacao:TokenRenovacao:DuracaoDias"] = "7"
                })
                .Build();

            var manipulador = new ManipuladorHttpUsuariosTeste();
            var servicos = new ServiceCollection();
            servicos.AddLogging();
            servicos.AddSingleton<TimeProvider>(TimeProvider.System);
            servicos.AddSingleton<IConfiguration>(configuracao);
            servicos.AddSingleton<IHostEnvironment>(new AmbienteHospedagemTeste(ambienteExecucao));
            RegistroDependenciasInfraestrutura.AdicionarInfraestruturaIdentidade(
                servicos,
                "Server=localhost;Port=3306;Database=identidade",
                configuracao,
                new AmbienteHospedagemTeste(ambienteExecucao));
            var eventos = new RegistroEventosTeste();
            servicos.AddSingleton<IRegistroEventos>(eventos);
            servicos.AddHttpClient(typeof(IIntegracaoHttpUsuarios).Name)
                .ConfigurePrimaryHttpMessageHandler(() => manipulador);

            var provedor = servicos.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });

            return new AmbienteIntegracao(
                provedor,
                manipulador,
                eventos,
                caminhoPublico,
                caminhoPublicoAcesso,
                diretorio);
        }
        catch
        {
            if (Directory.Exists(diretorio))
            {
                Directory.Delete(diretorio, recursive: true);
            }

            throw;
        }
    }

    private sealed class ManipuladorHttpUsuariosTeste : HttpMessageHandler
    {
        public HttpStatusCode CodigoResposta { get; set; } = HttpStatusCode.Created;

        public TimeSpan? RetryAfter { get; set; }

        public Exception? ExcecaoEnvio { get; set; }

        public int QuantidadeChamadas { get; private set; }

        public HttpMethod? Metodo { get; private set; }

        public string? Endereco { get; private set; }

        public string? ChaveIdempotencia { get; private set; }

        public string? Corpo { get; private set; }

        public string? TokenBearer { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage requisicao,
            CancellationToken tokenCancelamento)
        {
            QuantidadeChamadas++;
            Metodo = requisicao.Method;
            Endereco = requisicao.RequestUri?.ToString();
            ChaveIdempotencia = requisicao.Headers.GetValues("Idempotency-Key").Single();
            TokenBearer = requisicao.Headers.Authorization?.Parameter;
            Corpo = await requisicao.Content!.ReadAsStringAsync(tokenCancelamento);

            if (ExcecaoEnvio is not null)
            {
                throw ExcecaoEnvio;
            }

            var resposta = new HttpResponseMessage(CodigoResposta);
            if (RetryAfter is { } intervalo)
            {
                resposta.Headers.RetryAfter = new RetryConditionHeaderValue(intervalo);
            }

            return resposta;
        }
    }

    private sealed class AmbienteHospedagemTeste(string ambienteExecucao) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = ambienteExecucao;

        public string ApplicationName { get; set; } = "Identidade.Infraestrutura.Testes";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class RegistroEventosTeste : IRegistroEventos
    {
        public Exception? ExcecaoRegistrada { get; private set; }

        public void RegistrarInformacao(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }

        public void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }

        public void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao)
        {
            ExcecaoRegistrada = excecao;
        }

        public void RegistrarDepuracao(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }
    }

    private sealed class AmbienteIntegracao(
        ServiceProvider servicos,
        ManipuladorHttpUsuariosTeste manipulador,
        RegistroEventosTeste eventos,
        string caminhoChavePublica,
        string caminhoChavePublicaTokenAcesso,
        string diretorio) : IDisposable
    {
        public ServiceProvider Servicos { get; } = servicos;

        public ManipuladorHttpUsuariosTeste Manipulador { get; } = manipulador;

        public RegistroEventosTeste Eventos { get; } = eventos;

        public string CaminhoChavePublica { get; } = caminhoChavePublica;

        public string CaminhoChavePublicaTokenAcesso { get; } = caminhoChavePublicaTokenAcesso;

        public void Dispose()
        {
            Servicos.Dispose();
            if (Directory.Exists(diretorio))
            {
                Directory.Delete(diretorio, recursive: true);
            }
        }
    }
}
