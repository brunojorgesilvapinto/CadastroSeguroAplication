using Identidade.API.Configuracao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao;
using Identidade.Aplicacao.Modelos;
using Identidade.Aplicacao.Servicos;
using Identidade.Dominio;
using Identidade.Infraestrutura;
using Identidade.Infraestrutura.Persistencia.Repositorios;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Net.Http.Json;
using System.Collections.Concurrent;

namespace Identidade.API.Testes;

public sealed class TestesInicializacaoApi : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly string _diretorioTeste;
    private readonly string _caminhoChaveTokenAcesso;

    public TestesInicializacaoApi(WebApplicationFactory<Program> fabrica)
    {
        _diretorioTeste = Path.Combine(Path.GetTempPath(), "Identidade.API.Testes", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_diretorioTeste);
        var caminhoCertificado = Path.Combine(_diretorioTeste, "certificado.pfx");
        var caminhoChavePrivadaJwt = Path.Combine(_diretorioTeste, "chave-jwt-ativa.pem");
        var caminhoChavePublicaAnterior = Path.Combine(_diretorioTeste, "chave-jwt-anterior.pem");
        _caminhoChaveTokenAcesso = Path.Combine(_diretorioTeste, "chave-token-acesso.pem");
        var caminhoChaveTokenAcessoAnterior = Path.Combine(_diretorioTeste, "chave-token-acesso-anterior.pem");
        var senhaCertificado = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        using (var chave = RSA.Create(2048))
        {
            var requisicaoCertificado = new CertificateRequest(
                "CN=Identidade API Testes",
                chave,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            using var certificado = requisicaoCertificado.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddDays(-1),
                DateTimeOffset.UtcNow.AddDays(30));
            File.WriteAllBytes(caminhoCertificado, certificado.Export(X509ContentType.Pkcs12, senhaCertificado));
        }

        using (var chaveJwtAtiva = RSA.Create(2048))
        {
            File.WriteAllText(caminhoChavePrivadaJwt, chaveJwtAtiva.ExportPkcs8PrivateKeyPem());
        }

        using (var chaveJwtAnterior = RSA.Create(2048))
        {
            File.WriteAllText(caminhoChavePublicaAnterior, chaveJwtAnterior.ExportSubjectPublicKeyInfoPem());
        }

        using (var chaveTokenAcesso = RSA.Create(2048))
        {
            File.WriteAllText(_caminhoChaveTokenAcesso, chaveTokenAcesso.ExportPkcs8PrivateKeyPem());
        }

        using (var chaveTokenAcessoAnterior = RSA.Create(2048))
        {
            File.WriteAllText(
                caminhoChaveTokenAcessoAnterior,
                chaveTokenAcessoAnterior.ExportSubjectPublicKeyInfoPem());
        }

        var configuracoes = new Dictionary<string, string?>
        {
            ["Seguranca:ImpressaoDigital:ChaveBase64"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["ProtecaoDados:Certificado:Caminho"] = caminhoCertificado,
            ["ProtecaoDados:Certificado:Senha"] = senhaCertificado,
            ["ProtecaoDados:DiretorioChavesLocal"] = Path.Combine(_diretorioTeste, "chaves"),
            ["Usuarios:TempoLimiteSegundos"] = "10",
            ["Usuarios:Autenticacao:DuracaoTokenSegundos"] = "300",
            ["Usuarios:Autenticacao:Emissor"] = "Identidade-Testes",
            ["Usuarios:Autenticacao:Audiencia"] = "Usuarios-Testes",
            ["Usuarios:Autenticacao:ClienteId"] = "identidade",
            ["Usuarios:Autenticacao:ChavePrivada:CaminhoArquivo"] = caminhoChavePrivadaJwt,
            ["Usuarios:Autenticacao:ChavePrivada:Kid"] = "chave-ativa-teste",
            ["Usuarios:Autenticacao:ChavesPublicasAnteriores:0:Kid"] = "chave-anterior-teste",
            ["Usuarios:Autenticacao:ChavesPublicasAnteriores:0:CaminhoArquivo"] = caminhoChavePublicaAnterior,
            ["Autenticacao:TokenAcesso:Emissor"] = "Identidade-Testes",
            ["Autenticacao:TokenAcesso:Audiencia"] = "AplicacaoCadastro-Testes",
            ["Autenticacao:TokenAcesso:DuracaoSegundos"] = "900",
            ["Autenticacao:TokenAcesso:ChavePrivada:CaminhoArquivo"] = _caminhoChaveTokenAcesso,
            ["Autenticacao:TokenAcesso:ChavePrivada:Kid"] = "chave-acesso-teste",
            ["Autenticacao:TokenAcesso:ChavesPublicasAnteriores:0:Kid"] = "chave-anterior-token-acesso-teste",
            ["Autenticacao:TokenAcesso:ChavesPublicasAnteriores:0:CaminhoArquivo"] = caminhoChaveTokenAcessoAnterior,
            ["Autenticacao:TokenRenovacao:DuracaoDias"] = "7"
        };

        _fabrica = fabrica.WithWebHostBuilder(construtor =>
        {
            construtor.UseEnvironment("Development");
            foreach (var (chave, valor) in configuracoes)
            {
                construtor.UseSetting(chave, valor);
            }
        });
    }

    [Fact]
    public async Task InicializacaoDisponibilizaOpenApiSemConectarAoBanco()
    {
        using var cliente = _fabrica.CreateClient();

        using var resposta = await cliente.GetAsync("/openapi/v1.json");

        Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
        Assert.Contains("openapi", await resposta.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void InicializacaoRegistraImplementacoesReaisDeAplicacaoEInfraestrutura()
    {
        var servicosAplicacao = new ServiceCollection();
        servicosAplicacao.AdicionarServicosAplicacao(new ConfigurationBuilder().Build());

        var registroServico = Assert.Single(servicosAplicacao,
            descritor => descritor.ServiceType == typeof(ServicoElegibilidadeAutenticacao));
        Assert.Equal(typeof(ServicoElegibilidadeAutenticacao), registroServico.ImplementationType);
        Assert.Contains(servicosAplicacao, descritor =>
            descritor.ServiceType == typeof(IServicoCadastroIdentidade)
            && descritor.ImplementationType == typeof(ServicoCadastroIdentidade));

        using var escopo = _fabrica.Services.CreateScope();
        var provedor = escopo.ServiceProvider;

        Assert.IsType<RepositorioIdentidade>(provedor.GetRequiredService<IRepositorioIdentidade>());
        Assert.IsType<RegistroEventos>(provedor.GetRequiredService<IRegistroEventos>());
        Assert.IsType<ServicoElegibilidadeAutenticacao>(provedor.GetRequiredService<ServicoElegibilidadeAutenticacao>());
        Assert.IsType<ServicoCadastroIdentidade>(provedor.GetRequiredService<IServicoCadastroIdentidade>());
    }

    [Fact]
    public async Task CorsNaoPermiteOrigemNaoConfigurada()
    {
        using var cliente = _fabrica.CreateClient();
        using var requisicao = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json");
        requisicao.Headers.Add("Origin", "https://origem-nao-configurada.exemplo");

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.False(resposta.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task RotaInexistenteRetornaProblemaHttp()
    {
        using var cliente = _fabrica.CreateClient();

        using var resposta = await cliente.GetAsync("/rota-inexistente");

        Assert.Equal(System.Net.HttpStatusCode.NotFound, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task JwksPublicaChavesAtivaEAnteriorSemMaterialPrivado()
    {
        using var cliente = _fabrica.CreateClient();

        using var resposta = await cliente.GetAsync("/.well-known/jwks.json");

        Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
        Assert.True(resposta.Headers.CacheControl?.Public);
        Assert.Equal(TimeSpan.FromSeconds(60), resposta.Headers.CacheControl?.MaxAge);

        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
        var chaves = documento.RootElement.GetProperty("keys").EnumerateArray().ToArray();

        Assert.Equal(4, chaves.Length);
        Assert.Contains(chaves, chave => chave.GetProperty("kid").GetString() == "chave-ativa-teste");
        Assert.Contains(chaves, chave => chave.GetProperty("kid").GetString() == "chave-anterior-teste");
        Assert.Contains(chaves, chave => chave.GetProperty("kid").GetString() == "chave-acesso-teste");
        Assert.Contains(chaves, chave => chave.GetProperty("kid").GetString() == "chave-anterior-token-acesso-teste");
        Assert.All(chaves, chave =>
        {
            Assert.Equal("RSA", chave.GetProperty("kty").GetString());
            Assert.Equal("RS256", chave.GetProperty("alg").GetString());
            Assert.False(chave.TryGetProperty("d", out _));
            Assert.False(chave.TryGetProperty("p", out _));
            Assert.False(chave.TryGetProperty("q", out _));
        });
    }

    [Fact]
    public async Task InicializacaoNaoExigeChaveDeServicoAteUsarIntegracao()
    {
        using var fabricaSemChave = _fabrica.WithWebHostBuilder(construtor =>
            construtor.UseSetting("Usuarios:Autenticacao:ChavePrivada:CaminhoArquivo", string.Empty));
        using var cliente = fabricaSemChave.CreateClient();

        using var resposta = await cliente.GetAsync("/openapi/v1.json");

        Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task LivenessPermaneceSaudavelEnquantoReadinessFalhaSemBanco()
    {
        using var fabrica = CriarFabricaApi(disponibilidadeBanco: false);
        using var cliente = fabrica.CreateClient();

        using var liveness = await cliente.GetAsync("/health/live");
        using var readiness = await cliente.GetAsync("/health/ready");
        var corpo = await readiness.Content.ReadAsStringAsync();

        Assert.Equal(System.Net.HttpStatusCode.OK, liveness.StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.ServiceUnavailable, readiness.StatusCode);
        Assert.Contains("Indisponivel", corpo);
        Assert.DoesNotContain("mysql", corpo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("exception", corpo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ReadinessFicaSaudavelQuandoRepositoryConfirmaBancoESchema()
    {
        using var fabrica = CriarFabricaApi(disponibilidadeBanco: true);
        using var cliente = fabrica.CreateClient();

        using var resposta = await cliente.GetAsync("/health/ready");

        Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
        Assert.Contains("Saudavel", await resposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task JwtBearerValidaAssinaturaEmissorAudienciaEExpiracao()
    {
        using var escopo = _fabrica.Services.CreateScope();
        var servicos = escopo.ServiceProvider;
        var opcoesJwt = servicos.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme).TokenValidationParameters;
        Assert.True(opcoesJwt.ValidateIssuer);
        Assert.Equal("Identidade-Testes", opcoesJwt.ValidIssuer);
        Assert.True(opcoesJwt.ValidateAudience);
        Assert.Equal("AplicacaoCadastro-Testes", opcoesJwt.ValidAudience);
        var emissao = await servicos.GetRequiredService<IEmissorTokens>()
            .Emitir(Guid.NewGuid(), CancellationToken.None);
        Assert.True(emissao.Sucesso);

        var tokenValido = await AutenticarToken(servicos, emissao.Valor!.TokenAcesso);
        Assert.True(tokenValido.Succeeded);
        var jwtValido = new JwtSecurityTokenHandler().ReadJwtToken(emissao.Valor.TokenAcesso);
        Assert.Equal("Identidade-Testes", jwtValido.Issuer);

        var tokenEmissorInvalido = CriarTokenTeste(
            "OutroEmissor",
            "AplicacaoCadastro-Testes",
            DateTime.UtcNow.AddMinutes(-1),
            DateTime.UtcNow.AddMinutes(5));
        Assert.Equal("OutroEmissor", new JwtSecurityTokenHandler().ReadJwtToken(tokenEmissorInvalido).Issuer);
        var autenticacaoEmissorInvalido = await AutenticarToken(servicos, tokenEmissorInvalido);
        Assert.False(autenticacaoEmissorInvalido.Succeeded);

        var tokenAudienciaInvalida = CriarTokenTeste(
            "Identidade-Testes",
            "OutraAudiencia",
            DateTime.UtcNow.AddMinutes(-1),
            DateTime.UtcNow.AddMinutes(5));
        Assert.False((await AutenticarToken(servicos, tokenAudienciaInvalida)).Succeeded);

        var tokenExpirado = CriarTokenTeste(
            "Identidade-Testes",
            "AplicacaoCadastro-Testes",
            DateTime.UtcNow.AddMinutes(-10),
            DateTime.UtcNow.AddMinutes(-2));
        Assert.False((await AutenticarToken(servicos, tokenExpirado)).Succeeded);

        var tokenAssinaturaInvalida = CriarTokenTeste(
            "Identidade-Testes",
            "AplicacaoCadastro-Testes",
            DateTime.UtcNow.AddMinutes(-1),
            DateTime.UtcNow.AddMinutes(5),
            assinaturaInvalida: true);
        Assert.False((await AutenticarToken(servicos, tokenAssinaturaInvalida)).Succeeded);
    }

    [Theory]
    [InlineData(SituacaoCadastro.Ativo, System.Net.HttpStatusCode.Created)]
    [InlineData(SituacaoCadastro.Pendente, System.Net.HttpStatusCode.Accepted)]
    [InlineData(SituacaoCadastro.RevisaoNecessaria, System.Net.HttpStatusCode.Accepted)]
    public async Task CadastroMapeiaEstadoDeAplicacaoParaStatusHttp(
        SituacaoCadastro situacao,
        System.Net.HttpStatusCode statusEsperado)
    {
        var identificador = Guid.NewGuid();
        var servicoCadastro = new ServicoCadastroTeste(Resultado<RespostaCadastroIdentidade>.CriarSucesso(
            new RespostaCadastroIdentidade(identificador, situacao, "segredo-de-teste")));
        using var fabrica = CriarFabricaApi(servicoCadastro);
        using var cliente = fabrica.CreateClient();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cadastros")
        {
            Content = new StringContent(
                "{\"identificadorAcesso\":\"acesso-teste\",\"senha\":\"senha-teste\"}",
                System.Text.Encoding.UTF8,
                "application/json")
        };
        requisicao.Headers.Add("Idempotency-Key", "chave-teste");

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(statusEsperado, resposta.StatusCode);
        Assert.Equal("chave-teste", servicoCadastro.UltimaSolicitacao!.ChaveIdempotencia);
        using var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
        Assert.Equal(situacao.ToString(), corpo.RootElement.GetProperty("situacao").GetString());
        Assert.Equal("segredo-de-teste", corpo.RootElement.GetProperty("segredoConsulta").GetString());
        Assert.Contains($"/api/v1/cadastros/{identificador}/status", resposta.Headers.Location!.ToString());
    }

    [Fact]
    public async Task ConsultaUsaHeaderSecretoERetornaSomenteEstado()
    {
        var identificador = Guid.NewGuid();
        var servicoConsulta = new ServicoConsultaTeste(Resultado<RespostaConsultaCadastro>.CriarSucesso(
            new RespostaConsultaCadastro(identificador, SituacaoCadastro.Pendente)));
        using var fabrica = CriarFabricaApi(servicoConsulta: servicoConsulta);
        using var cliente = fabrica.CreateClient();
        using var requisicao = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/cadastros/{identificador}/status");
        requisicao.Headers.Add("X-Segredo-Consulta", "segredo-de-teste");

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(System.Net.HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("segredo-de-teste", servicoConsulta.UltimaSolicitacao!.SegredoConsulta);
        using var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
        Assert.Equal(identificador.ToString(), corpo.RootElement.GetProperty("identificadorIdentidade").GetString());
        Assert.Equal("Pendente", corpo.RootElement.GetProperty("situacao").GetString());
        Assert.False(corpo.RootElement.TryGetProperty("segredoConsulta", out _));
    }

    [Fact]
    public async Task ConsultaAplicaLimiteDeDezRequisicoesPorMinutoPorEnderecoDeOrigem()
    {
        var identificador = Guid.NewGuid();
        var servicoConsulta = new ServicoConsultaTeste(Resultado<RespostaConsultaCadastro>.CriarSucesso(
            new RespostaConsultaCadastro(identificador, SituacaoCadastro.Ativo)));
        using var fabrica = CriarFabricaApi(servicoConsulta: servicoConsulta);
        using var cliente = fabrica.CreateClient();
        var respostas = new List<System.Net.HttpStatusCode>();

        for (var indice = 0; indice < 11; indice++)
        {
            using var requisicao = new HttpRequestMessage(
                HttpMethod.Get,
                $"/api/v1/cadastros/{identificador}/status");
            requisicao.Headers.Add("X-Segredo-Consulta", "segredo-de-teste");
            using var resposta = await cliente.SendAsync(requisicao);
            respostas.Add(resposta.StatusCode);
        }

        Assert.Equal(10, respostas.Count(status => status == System.Net.HttpStatusCode.OK));
        Assert.Equal(System.Net.HttpStatusCode.TooManyRequests, respostas[^1]);
    }

    [Fact]
    public async Task LoginERefreshTokenRetornamContratosHttpEsperados()
    {
        var emissao = CriarTokensTeste();
        var servicoAutenticacao = new ServicoAutenticacaoTeste(Resultado<TokensAutenticacao>.CriarSucesso(emissao));
        var servicoRenovacao = new ServicoTokensRenovacaoTeste(Resultado<TokensAutenticacao>.CriarSucesso(emissao));
        using var fabrica = CriarFabricaApi(
            servicoAutenticacao: servicoAutenticacao,
            servicoRenovacao: servicoRenovacao);
        using var cliente = fabrica.CreateClient();

        using var respostaLogin = await cliente.PostAsJsonAsync(
            "/api/v1/autenticacao",
            new { identificadorAcesso = "acesso-teste", senha = "senha-teste" });
        Assert.Equal(System.Net.HttpStatusCode.OK, respostaLogin.StatusCode);
        using var corpoLogin = JsonDocument.Parse(await respostaLogin.Content.ReadAsStringAsync());
        Assert.Equal("token-acesso-teste", corpoLogin.RootElement.GetProperty("tokenAcesso").GetString());
        Assert.Equal("token-renovacao-teste", corpoLogin.RootElement.GetProperty("tokenRenovacao").GetString());

        using var respostaRenovacao = await cliente.PostAsJsonAsync(
            "/api/v1/autenticacao/renovar",
            new { tokenRenovacao = "token-anterior" });
        Assert.Equal(System.Net.HttpStatusCode.OK, respostaRenovacao.StatusCode);
        Assert.Equal("token-anterior", servicoRenovacao.UltimoToken);

        using var respostaRevogacao = await cliente.PostAsJsonAsync(
            "/api/v1/autenticacao/revogar",
            new { tokenRenovacao = "token-para-revogar" });
        Assert.Equal(System.Net.HttpStatusCode.NoContent, respostaRevogacao.StatusCode);
        Assert.Equal("token-para-revogar", servicoRenovacao.UltimoToken);
    }

    [Fact]
    public async Task LoginRejeitadoUsa401GenericoESofreRateLimit()
    {
        var servico = new ServicoAutenticacaoTeste(Resultado<TokensAutenticacao>.CriarFalha(
            new ErroAplicacao(
                CategoriaErroAplicacao.FalhaPermanente,
                "CredenciaisInvalidas",
                "As credenciais informadas não são válidas.")));
        var repositorioLimites = new RepositorioLimiteRequisicoesFalso();
        using var fabrica = CriarFabricaApi(
            servicoAutenticacao: servico,
            repositorioLimites: repositorioLimites);
        using var cliente = fabrica.CreateClient();

        using var respostaInicial = await EnviarLogin(cliente, 0);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, respostaInicial.StatusCode);
        Assert.Equal("application/problem+json", respostaInicial.Content.Headers.ContentType?.MediaType);

        for (var indice = 1; indice < 5; indice++)
        {
            using var resposta = await EnviarLogin(cliente, indice);
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, resposta.StatusCode);
        }

        using var respostaLimitada = await EnviarLogin(cliente, 5);
        Assert.Equal(System.Net.HttpStatusCode.TooManyRequests, respostaLimitada.StatusCode);
        Assert.Single(repositorioLimites.IdentificadoresParticao);
    }

    [Fact]
    public async Task ForwardedIpForjadoEhIgnoradoQuandoRequestOrigemNaoEhProxyConfiavel()
    {
        var servico = new ServicoAutenticacaoTeste(Resultado<TokensAutenticacao>.CriarFalha(
            new ErroAplicacao(
                CategoriaErroAplicacao.FalhaPermanente,
                "CredenciaisInvalidas",
                "As credenciais informadas não são válidas.")));
        var repositorioLimites = new RepositorioLimiteRequisicoesFalso();
        using var fabrica = CriarFabricaApi(
            servicoAutenticacao: servico,
            repositorioLimites: repositorioLimites);
        using var cliente = fabrica.CreateClient();

        for (var indice = 0; indice < 5; indice++)
        {
            using var resposta = await EnviarLogin(cliente, indice, $"192.0.2.{indice + 1}");
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, resposta.StatusCode);
        }

        using var respostaLimitada = await EnviarLogin(cliente, 6, "198.51.100.25");
        Assert.Equal(System.Net.HttpStatusCode.TooManyRequests, respostaLimitada.StatusCode);
        Assert.Single(repositorioLimites.IdentificadoresParticao);
    }

    [Fact]
    public async Task ProxyConfiavelPodeFornecerIpEncaminhadoParaParticionarLimite()
    {
        var servico = new ServicoAutenticacaoTeste(Resultado<TokensAutenticacao>.CriarFalha(
            new ErroAplicacao(
                CategoriaErroAplicacao.FalhaPermanente,
                "CredenciaisInvalidas",
                "As credenciais informadas não são válidas.")));
        var repositorioLimites = new RepositorioLimiteRequisicoesFalso();
        using var fabrica = CriarFabricaApi(
            servicoAutenticacao: servico,
            repositorioLimites: repositorioLimites,
            proxiesConfiaveis: ["127.0.0.1", "::1"]);
        using var cliente = fabrica.CreateClient();

        for (var indice = 0; indice < 6; indice++)
        {
            using var resposta = await EnviarLogin(cliente, indice, $"198.51.100.{indice + 1}");
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, resposta.StatusCode);
        }

        Assert.Equal(6, repositorioLimites.IdentificadoresParticao.Count);
    }

    [Fact]
    public async Task HostForjadoEhRejeitadoPeloFiltroDeHosts()
    {
        using var cliente = _fabrica.CreateClient();
        using var requisicao = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        requisicao.Headers.Host = "atacante.example";

        using var resposta = await cliente.SendAsync(requisicao);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public void ConfiguracaoDeHostsComWildcardEhRejeitadaForaDeDevelopment()
    {
        using var fabrica = _fabrica.WithWebHostBuilder(construtor =>
        {
            construtor.UseEnvironment("Production");
            construtor.UseSetting("AllowedHosts", "*");
        });

        var excecao = Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());

        Assert.Contains("AllowedHosts", excecao.ToString(), StringComparison.Ordinal);
    }

    private WebApplicationFactory<Program> CriarFabricaApi(
        ServicoCadastroTeste? servicoCadastro = null,
        ServicoConsultaTeste? servicoConsulta = null,
        ServicoAutenticacaoTeste? servicoAutenticacao = null,
        ServicoTokensRenovacaoTeste? servicoRenovacao = null,
        bool? disponibilidadeBanco = null,
        RepositorioLimiteRequisicoesFalso? repositorioLimites = null,
        string[]? proxiesConfiaveis = null)
    {
        servicoCadastro ??= new ServicoCadastroTeste(Resultado<RespostaCadastroIdentidade>.CriarSucesso(
            new RespostaCadastroIdentidade(Guid.NewGuid(), SituacaoCadastro.Pendente, "segredo-de-teste")));
        servicoConsulta ??= new ServicoConsultaTeste(Resultado<RespostaConsultaCadastro>.CriarSucesso(
            new RespostaConsultaCadastro(Guid.NewGuid(), SituacaoCadastro.Pendente)));
        servicoAutenticacao ??= new ServicoAutenticacaoTeste(Resultado<TokensAutenticacao>.CriarSucesso(CriarTokensTeste()));
        servicoRenovacao ??= new ServicoTokensRenovacaoTeste(Resultado<TokensAutenticacao>.CriarSucesso(CriarTokensTeste()));

        repositorioLimites ??= new RepositorioLimiteRequisicoesFalso();
        return _fabrica.WithWebHostBuilder(construtor =>
        {
            if (proxiesConfiaveis is not null)
            {
                for (var indice = 0; indice < proxiesConfiaveis.Length; indice++)
                {
                    construtor.UseSetting($"Proxies:EnderecosConfiaveis:{indice}", proxiesConfiaveis[indice]);
                }
            }

            construtor.ConfigureTestServices(servicos =>
            {
                servicos.RemoveAll<IServicoCadastroIdentidade>();
                servicos.RemoveAll<IServicoConsultaCadastro>();
                servicos.RemoveAll<IServicoAutenticacao>();
                servicos.RemoveAll<IServicoTokensRenovacao>();
                if (disponibilidadeBanco is { } bancoDisponivel)
                {
                    servicos.RemoveAll<IRepositorioDisponibilidadeBanco>();
                    servicos.AddSingleton<IRepositorioDisponibilidadeBanco>(
                        new RepositorioDisponibilidadeFalso(bancoDisponivel));
                }
                servicos.RemoveAll<IRepositorioLimiteRequisicoes>();
                servicos.AddSingleton<IRepositorioLimiteRequisicoes>(repositorioLimites);
                servicos.AddSingleton<IServicoCadastroIdentidade>(servicoCadastro);
                servicos.AddSingleton<IServicoConsultaCadastro>(servicoConsulta);
                servicos.AddSingleton<IServicoAutenticacao>(servicoAutenticacao);
                servicos.AddSingleton<IServicoTokensRenovacao>(servicoRenovacao);
            });
        });
    }

    private static async Task<HttpResponseMessage> EnviarLogin(HttpClient cliente, int indice, string? enderecoEncaminhado = null)
    {
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/v1/autenticacao")
        {
            Content = JsonContent.Create(new { identificadorAcesso = "acesso", senha = "senha" })
        };
        if (enderecoEncaminhado is not null)
        {
            requisicao.Headers.TryAddWithoutValidation("X-Forwarded-For", enderecoEncaminhado);
            requisicao.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");
        }

        requisicao.Headers.Add("X-Indice-Teste", indice.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return await cliente.SendAsync(requisicao);
    }

    private static TokensAutenticacao CriarTokensTeste() =>
        new("token-acesso-teste", DateTimeOffset.UtcNow.AddMinutes(15), "token-renovacao-teste", DateTimeOffset.UtcNow.AddDays(7));

    private static async Task<AuthenticateResult> AutenticarToken(IServiceProvider servicos, string token)
    {
        using var escopo = servicos.GetRequiredService<IServiceScopeFactory>().CreateScope();
        var contexto = new DefaultHttpContext { RequestServices = escopo.ServiceProvider };
        contexto.Request.Headers.Authorization = $"Bearer {token}";
        return await escopo.ServiceProvider.GetRequiredService<IAuthenticationService>()
            .AuthenticateAsync(contexto, JwtBearerDefaults.AuthenticationScheme);
    }

    private string CriarTokenTeste(
        string emissor,
        string audiencia,
        DateTime naoAntes,
        DateTime expira,
        bool assinaturaInvalida = false)
    {
        using var chave = RSA.Create(2048);
        if (!assinaturaInvalida)
        {
            chave.ImportFromPem(File.ReadAllText(_caminhoChaveTokenAcesso));
        }
        var fabricaCriptografia = new CryptoProviderFactory { CacheSignatureProviders = false };
        var credenciais = new SigningCredentials(
            new RsaSecurityKey(chave) { KeyId = "chave-acesso-teste", CryptoProviderFactory = fabricaCriptografia },
            SecurityAlgorithms.RsaSha256)
        {
            CryptoProviderFactory = fabricaCriptografia
        };
        var token = new JwtSecurityToken(
            emissor,
            audiencia,
            [new Claim(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString("D"))],
            naoAntes,
            expira,
            credenciais);
        token.Header["kid"] = "chave-acesso-teste";
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class ServicoCadastroTeste(Resultado<RespostaCadastroIdentidade> resultado)
        : IServicoCadastroIdentidade
    {
        public SolicitacaoCadastroIdentidade? UltimaSolicitacao { get; private set; }

        public Task<Resultado<RespostaCadastroIdentidade>> Cadastrar(
            SolicitacaoCadastroIdentidade solicitacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            UltimaSolicitacao = solicitacao;
            return Task.FromResult(resultado);
        }
    }

    private sealed class ServicoConsultaTeste(Resultado<RespostaConsultaCadastro> resultado)
        : IServicoConsultaCadastro
    {
        public SolicitacaoConsultaCadastro? UltimaSolicitacao { get; private set; }

        public Task<Resultado<RespostaConsultaCadastro>> Consultar(
            SolicitacaoConsultaCadastro solicitacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            UltimaSolicitacao = solicitacao;
            return Task.FromResult(resultado);
        }
    }

    private sealed class ServicoAutenticacaoTeste(Resultado<TokensAutenticacao> resultado)
        : IServicoAutenticacao
    {
        public int QuantidadeChamadas { get; private set; }

        public Task<Resultado<TokensAutenticacao>> Autenticar(
            SolicitacaoAutenticacao solicitacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeChamadas++;
            return Task.FromResult(resultado);
        }
    }

    private sealed class ServicoTokensRenovacaoTeste(Resultado<TokensAutenticacao> resultado)
        : IServicoTokensRenovacao
    {
        public string? UltimoToken { get; private set; }

        public Task<Resultado<TokensAutenticacao>> Renovar(string tokenRenovacao, CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            UltimoToken = tokenRenovacao;
            return Task.FromResult(resultado);
        }

        public Task<Resultado<bool>> Revogar(string tokenRenovacao, CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            UltimoToken = tokenRenovacao;
            return Task.FromResult(Resultado<bool>.CriarSucesso(true));
        }
    }

    private sealed class RepositorioDisponibilidadeFalso(bool disponivel) : IRepositorioDisponibilidadeBanco
    {
        public Task<bool> BancoEEsquemaDisponiveis(CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            return Task.FromResult(disponivel);
        }
    }

    private sealed class RepositorioLimiteRequisicoesFalso : IRepositorioLimiteRequisicoes
    {
        private readonly ConcurrentDictionary<(string Particao, long InicioJanelaTicks), int> _contadores = new();

        public IReadOnlyCollection<string> IdentificadoresParticao =>
            _contadores.Keys.Select(chave => chave.Particao).Distinct(StringComparer.Ordinal).ToArray();

        public Task<DateTimeOffset?> TentarConsumir(
            string identificadorParticao,
            DateTime inicioJanelaUtc,
            DateTime fimJanelaUtc,
            int limite,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            var chave = (identificadorParticao, inicioJanelaUtc.Ticks);
            var quantidade = _contadores.AddOrUpdate(chave, 1, (_, existente) => existente + 1);
            return Task.FromResult<DateTimeOffset?>(quantidade <= limite
                ? null
                : new DateTimeOffset(DateTime.SpecifyKind(fimJanelaUtc, DateTimeKind.Utc)));
        }
    }

    public void Dispose()
    {
        _fabrica.Dispose();
        if (Directory.Exists(_diretorioTeste))
        {
            Directory.Delete(_diretorioTeste, recursive: true);
        }
    }
}
