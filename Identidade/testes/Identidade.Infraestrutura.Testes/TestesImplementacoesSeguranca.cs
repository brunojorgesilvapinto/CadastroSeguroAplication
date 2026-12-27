using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;
using Identidade.Infraestrutura.Seguranca;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Identidade.Infraestrutura.Testes;

public sealed class TestesImplementacoesSeguranca
{
    [Fact]
    public async Task ProtecaoCredenciaisGeraHashNaoReversivelEVerificaSenha()
    {
        var protecao = new ProtecaoCredenciais(new PasswordHasher<object>());

        var hash = await protecao.GerarHashSenha("senha-de-teste", CancellationToken.None);

        Assert.NotEqual("senha-de-teste", hash);
        Assert.True((await protecao.VerificarSenha("senha-de-teste", hash, CancellationToken.None)).SenhaValida);
        Assert.False((await protecao.VerificarSenha("senha-incorreta", hash, CancellationToken.None)).SenhaValida);
    }

    [Fact]
    public async Task ProtecaoCredenciaisSinalizaEAtualizaHashAntigo()
    {
        var codificadorAntigo = new PasswordHasher<object>(Options.Create(new PasswordHasherOptions
        {
            IterationCount = 1
        }));
        var hashAntigo = codificadorAntigo.HashPassword(new object(), "senha-de-teste");
        var protecao = new ProtecaoCredenciais(new PasswordHasher<object>());

        var verificacaoAntiga = await protecao.VerificarSenha(
            "senha-de-teste",
            hashAntigo,
            CancellationToken.None);
        var hashNovo = await protecao.GerarHashSenha("senha-de-teste", CancellationToken.None);
        var verificacaoNova = await protecao.VerificarSenha(
            "senha-de-teste",
            hashNovo,
            CancellationToken.None);

        Assert.True(verificacaoAntiga.SenhaValida);
        Assert.True(verificacaoAntiga.RehashNecessario);
        Assert.True(verificacaoNova.SenhaValida);
        Assert.False(verificacaoNova.RehashNecessario);
    }

    [Fact]
    public async Task ImpressaoDigitalEhEstavelVersionadaEIncluiConteudoDaSolicitacao()
    {
        var opcoes = Options.Create(new OpcoesImpressaoDigitalCadastro
        {
            ChaveBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        });
        var impressao = new ImpressaoDigitalCadastro(opcoes);
        var solicitacao = new SolicitacaoCadastroIdentidade("acesso", "senha-um", "chave-um");

        var resultado = await impressao.Gerar(solicitacao, CancellationToken.None);
        var repeticao = await impressao.Gerar(
            new SolicitacaoCadastroIdentidade("ACESSO", "senha-um", "chave-dois"),
            CancellationToken.None);
        var conteudoDiferente = await impressao.Gerar(
            new SolicitacaoCadastroIdentidade("acesso", "senha-dois", "chave-um"),
            CancellationToken.None);

        Assert.Equal(64, resultado.Length);
        Assert.Equal(resultado, repeticao);
        Assert.NotEqual(resultado, conteudoDiferente);
        Assert.DoesNotContain("senha-um", resultado);
    }

    [Fact]
    public async Task ImpressaoDigitalMantemAcessoAChaveAnteriorAposRotacao()
    {
        var chaveAntiga = RandomNumberGenerator.GetBytes(32);
        var chaveNova = RandomNumberGenerator.GetBytes(32);
        var solicitacao = new SolicitacaoCadastroIdentidade("acesso", "senha-um", "chave-um");
        var opcoes = Options.Create(new OpcoesImpressaoDigitalCadastro
        {
            ChaveBase64 = Convert.ToBase64String(chaveAntiga),
            VersaoChaveAtiva = "v2",
            ChavesBase64 = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["v2"] = Convert.ToBase64String(chaveNova)
            }
        });

        using var impressao = new ImpressaoDigitalCadastro(opcoes);
        var impressaoV1 = await impressao.Gerar(solicitacao, "v1", CancellationToken.None);
        var impressaoV2 = await impressao.Gerar(solicitacao, "v2", CancellationToken.None);
        var repeticaoPendenteV1 = await impressao.Gerar(solicitacao, "v1", CancellationToken.None);

        Assert.Equal("v2", impressao.VersaoChaveAtiva);
        Assert.NotEqual(impressaoV1, impressaoV2);
        Assert.Equal(impressaoV1, repeticaoPendenteV1);
    }

    [Fact]
    public async Task SegredoConsultaPodeSerRecuperadoAposRecriarProvedorComKeyRingPersistente()
    {
        var diretorioChaves = Path.Combine(Path.GetTempPath(), "Identidade.Testes", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(diretorioChaves);

        try
        {
            using var chave = RSA.Create(2048);
            var pedidoCertificado = new CertificateRequest(
                "CN=Identidade Testes",
                chave,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            using var certificado = pedidoCertificado.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddDays(-1),
                DateTimeOffset.UtcNow.AddDays(30));

            MaterialSegredoConsulta material;
            using (var provedor = CriarProvedorProtecao(diretorioChaves, certificado))
            {
                using var escopo = provedor.CreateScope();
                var protecao = escopo.ServiceProvider.GetRequiredService<IProtecaoSegredoConsulta>();
                material = await protecao
                    .Criar(CancellationToken.None);
                Assert.True(await protecao
                    .Verificar(material.Segredo, material.Verificador, CancellationToken.None));
                Assert.False(await protecao
                    .Verificar("segredo-incorreto", material.Verificador, CancellationToken.None));
            }

            using var provedorRecriado = CriarProvedorProtecao(diretorioChaves, certificado);
            using var escopoRecriado = provedorRecriado.CreateScope();
            var segredoRecuperado = await escopoRecriado.ServiceProvider.GetRequiredService<IProtecaoSegredoConsulta>()
                .Recuperar(material.ValorProtegido, CancellationToken.None);

            Assert.Equal(material.Segredo, segredoRecuperado);
        }
        finally
        {
            Directory.Delete(diretorioChaves, recursive: true);
        }
    }

    private static ServiceProvider CriarProvedorProtecao(string diretorioChaves, X509Certificate2 certificado)
    {
        var servicos = new ServiceCollection();
        servicos.AddDataProtection()
            .SetApplicationName("Identidade.Testes")
            .PersistKeysToFileSystem(new DirectoryInfo(diretorioChaves))
            .ProtectKeysWithCertificate(certificado);
        servicos.AddScoped<IProtecaoSegredoConsulta, ProtecaoSegredoConsulta>();
        return servicos.BuildServiceProvider(validateScopes: true);
    }
}
