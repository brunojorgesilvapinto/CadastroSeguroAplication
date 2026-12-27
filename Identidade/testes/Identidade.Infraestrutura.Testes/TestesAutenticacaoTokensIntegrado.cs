using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.IdentityModel.Tokens.Jwt;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Aplicacao.Servicos;
using Identidade.Dominio;
using Identidade.Infraestrutura;
using Identidade.Infraestrutura.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace Identidade.Infraestrutura.Testes;

[Collection(ColecaoTestesMysql.Nome)]
public sealed class TestesAutenticacaoTokensIntegrado
{
    private readonly BancoMysqlDeTeste _banco;

    public TestesAutenticacaoTokensIntegrado(BancoMysqlDeTeste banco)
    {
        _banco = banco;
    }

    [Fact]
    public async Task LoginEmiteJwtRefreshHashRotacionaERevogaFamiliaAoDetectarReutilizacao()
    {
        var opcoesBanco = new DbContextOptionsBuilder<ContextoIdentidade>()
            .UseMySQL(_banco.CadeiaConexao)
            .Options;
        await using (var contexto = new ContextoIdentidade(opcoesBanco))
        {
            await contexto.Database.EnsureDeletedAsync();
            await contexto.Database.MigrateAsync();
        }

        var diretorio = Path.Combine(
            Path.GetTempPath(),
            "Identidade.Autenticacao.Integracao",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(diretorio);
        var caminhoCertificado = Path.Combine(diretorio, "certificado.pfx");
        var senhaCertificado = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var caminhoChavePrivada = Path.Combine(diretorio, "chave-privada.pem");
        var caminhoChavePublica = Path.Combine(diretorio, "chave-publica.pem");

        using (var chaveCertificado = RSA.Create(2048))
        {
            var requisicao = new CertificateRequest(
                "CN=Identidade Autenticacao Integrada",
                chaveCertificado,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            using var certificado = requisicao.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddDays(-1),
                DateTimeOffset.UtcNow.AddDays(30));
            File.WriteAllBytes(caminhoCertificado, certificado.Export(X509ContentType.Pkcs12, senhaCertificado));
        }

        using (var chaveToken = RSA.Create(2048))
        {
            File.WriteAllText(caminhoChavePrivada, chaveToken.ExportPkcs8PrivateKeyPem());
            File.WriteAllText(caminhoChavePublica, chaveToken.ExportSubjectPublicKeyInfoPem());
        }

        try
        {
            var configuracao = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Seguranca:ImpressaoDigital:ChaveBase64"] =
                        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                    ["ProtecaoDados:NomeAplicacao"] = "Identidade.Testes.Autenticacao",
                    ["ProtecaoDados:Certificado:Caminho"] = caminhoCertificado,
                    ["ProtecaoDados:Certificado:Senha"] = senhaCertificado,
                    ["ProtecaoDados:DiretorioChavesLocal"] = Path.Combine(diretorio, "chaves"),
                    ["Autenticacao:TokenAcesso:Emissor"] = "Identidade-Testes",
                    ["Autenticacao:TokenAcesso:Audiencia"] = "Cadastro-Testes",
                    ["Autenticacao:TokenAcesso:DuracaoSegundos"] = "900",
                    ["Autenticacao:TokenAcesso:ChavePrivada:CaminhoArquivo"] = caminhoChavePrivada,
                    ["Autenticacao:TokenAcesso:ChavePrivada:Kid"] = "kid-autenticacao-teste",
                    ["Autenticacao:TokenRenovacao:DuracaoDias"] = "7"
                })
                .Build();

            var servicos = new ServiceCollection();
            servicos.AddLogging();
            servicos.AddSingleton<IConfiguration>(configuracao);
            servicos.AddSingleton<TimeProvider>(TimeProvider.System);
            RegistroDependenciasInfraestrutura.AdicionarInfraestruturaIdentidade(
                servicos,
                _banco.CadeiaConexao,
                configuracao,
                new AmbienteHospedagemTeste());
            servicos.AddScoped<ServicoElegibilidadeAutenticacao>();
            servicos.AddScoped<IServicoAutenticacao, ServicoAutenticacao>();
            servicos.AddScoped<IServicoTokensRenovacao, ServicoTokensRenovacao>();

            using var provedor = servicos.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });

            Guid identificadorIdentidade;
            using (var escopo = provedor.CreateScope())
            {
                var servicosEscopo = escopo.ServiceProvider;
                var hashSenha = await servicosEscopo.GetRequiredService<IProtecaoCredenciais>()
                    .GerarHashSenha("SenhaForteDeTeste123!", CancellationToken.None);
                var identidade = new ContaIdentidade(Guid.NewGuid(), "acesso-autenticacao", hashSenha);
                identidade.Ativar();
                identificadorIdentidade = identidade.Identificador;
                await using var contexto = servicosEscopo.GetRequiredService<ContextoIdentidade>();
                contexto.Identidades.Add(identidade);
                await contexto.SaveChangesAsync();
            }

            TokensAutenticacao tokensIniciais;
            using (var escopo = provedor.CreateScope())
            {
                var autenticacao = escopo.ServiceProvider.GetRequiredService<IServicoAutenticacao>();
                var resultadoLogin = await autenticacao.Autenticar(
                    new SolicitacaoAutenticacao("ACESSO-AUTENTICACAO", "SenhaForteDeTeste123!"),
                    CancellationToken.None);
                Assert.True(resultadoLogin.Sucesso);
                tokensIniciais = resultadoLogin.Valor!;
            }

            var leitorJwt = new JwtSecurityTokenHandler();
            var jwt = leitorJwt.ReadJwtToken(tokensIniciais.TokenAcesso);
            Assert.Equal(identificadorIdentidade.ToString("D"), jwt.Subject);
            Assert.Equal("Identidade-Testes", jwt.Issuer);
            Assert.Contains("Cadastro-Testes", jwt.Audiences);
            Assert.Equal("RS256", jwt.Header.Alg);
            Assert.Equal("kid-autenticacao-teste", jwt.Header.Kid);
            Assert.InRange((jwt.ValidTo - DateTime.UtcNow).TotalMinutes, 14.8, 15.0);

            using var chavePublica = RSA.Create();
            chavePublica.ImportFromPem(File.ReadAllText(caminhoChavePublica));
            leitorJwt.ValidateToken(tokensIniciais.TokenAcesso, new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = "Identidade-Testes",
                ValidateAudience = true,
                ValidAudience = "Cadastro-Testes",
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(1),
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new RsaSecurityKey(chavePublica) { KeyId = "kid-autenticacao-teste" },
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256]
            }, out _);

            await using (var contextoVerificacao = new ContextoIdentidade(opcoesBanco))
            {
                var registro = await contextoVerificacao.TokensRenovacao.AsNoTracking().SingleAsync();
                Assert.NotEqual(tokensIniciais.TokenRenovacao, registro.HashToken);
                Assert.Equal(64, registro.HashToken.Length);
                Assert.Equal(identificadorIdentidade, registro.IdentificadorIdentidade);
                Assert.Equal(7, (registro.ExpiraEmUtc - registro.CriadoEmUtc).TotalDays, precision: 3);
            }

            TokensAutenticacao tokensRotacionados;
            using (var escopo = provedor.CreateScope())
            {
                var renovacao = escopo.ServiceProvider.GetRequiredService<IServicoTokensRenovacao>();
                var resultadoRotacao = await renovacao.Renovar(tokensIniciais.TokenRenovacao, CancellationToken.None);
                Assert.True(resultadoRotacao.Sucesso);
                tokensRotacionados = resultadoRotacao.Valor!;
            }

            using (var escopo = provedor.CreateScope())
            {
                var renovacao = escopo.ServiceProvider.GetRequiredService<IServicoTokensRenovacao>();
                var reutilizacao = await renovacao.Renovar(tokensIniciais.TokenRenovacao, CancellationToken.None);
                Assert.False(reutilizacao.Sucesso);
                Assert.Equal("TokenRenovacaoInvalido", Assert.Single(reutilizacao.Erros).Codigo);
            }

            await using (var contextoVerificacao = new ContextoIdentidade(opcoesBanco))
            {
                var registros = await contextoVerificacao.TokensRenovacao.AsNoTracking().ToListAsync();
                Assert.Equal(2, registros.Count);
                Assert.All(registros, registro => Assert.NotNull(registro.RevogadoEmUtc));
                Assert.NotEqual(tokensRotacionados.TokenRenovacao, registros[1].HashToken);
            }

            using (var escopo = provedor.CreateScope())
            {
                var autenticacao = escopo.ServiceProvider.GetRequiredService<IServicoAutenticacao>();
                var falhaSenha = await autenticacao.Autenticar(
                    new SolicitacaoAutenticacao("acesso-autenticacao", "senha-incorreta"),
                    CancellationToken.None);
                Assert.False(falhaSenha.Sucesso);
                Assert.Equal("CredenciaisInvalidas", Assert.Single(falhaSenha.Erros).Codigo);
            }
        }
        finally
        {
            Directory.Delete(diretorio, recursive: true);
        }
    }

    private sealed class AmbienteHospedagemTeste : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "Identidade.Infraestrutura.Testes";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
