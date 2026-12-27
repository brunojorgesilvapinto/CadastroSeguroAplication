using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Aplicacao.Servicos;
using Identidade.Dominio;
using Identidade.Infraestrutura;
using Identidade.Infraestrutura.Persistencia;
using Identidade.Infraestrutura.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Identidade.Infraestrutura.Testes;

[Collection(ColecaoTestesMysql.Nome)]
public sealed class TestesCadastroIdentidadeIntegrado
{
    private readonly BancoMysqlDeTeste _banco;

    public TestesCadastroIdentidadeIntegrado(BancoMysqlDeTeste banco)
    {
        _banco = banco;
    }

    [Fact]
    public async Task CadastroRealEhAtomicoIdempotenteEResisteAReinicializacaoDosProvedores()
    {
        var opcoesBanco = new DbContextOptionsBuilder<ContextoIdentidade>()
            .UseMySQL(_banco.CadeiaConexao)
            .Options;
        await using (var contexto = new ContextoIdentidade(opcoesBanco))
        {
            await contexto.Database.EnsureDeletedAsync();
            await contexto.Database.MigrateAsync();
        }

        using var chaveCertificado = RSA.Create(2048);
        var pedidoCertificado = new CertificateRequest(
            "CN=Identidade Cadastro Integrado Testes",
            chaveCertificado,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        using var certificado = pedidoCertificado.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(30));

        var chaveHmac = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var chaveHmacNova = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var diretorioCertificado = Path.Combine(
            Path.GetTempPath(),
            "Identidade.Integracao.Testes",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(diretorioCertificado);
        var caminhoCertificado = Path.Combine(diretorioCertificado, "certificado.pfx");
        var senhaCertificado = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        File.WriteAllBytes(caminhoCertificado, certificado.Export(X509ContentType.Pkcs12, senhaCertificado));
        var solicitacao = new SolicitacaoCadastroIdentidade(
            "acesso-integrado",
            "senha-nao-persistida-em-claro",
            "chave-idempotencia-global");

        try
        {
            Resultado<RespostaCadastroIdentidade> primeiroResultado;
            using (var provedor = CriarProvedor(caminhoCertificado, senhaCertificado, chaveHmac))
            using (var escopo = provedor.CreateScope())
            {
                var servicos = escopo.ServiceProvider;
                var servico = servicos.GetRequiredService<ServicoCadastroIdentidade>();
                primeiroResultado = await servico.Cadastrar(solicitacao, CancellationToken.None);
                var registroPersistido = await servicos.GetRequiredService<IRepositorioCadastroIdentidade>()
                    .ObterPorChaveIdempotencia(solicitacao.ChaveIdempotencia, CancellationToken.None);
                Assert.Equal("v1", registroPersistido!.VersaoChaveImpressao);

                var consulta = servicos.GetRequiredService<IServicoConsultaCadastro>();
                var consultaAutorizada = await consulta.Consultar(
                    new SolicitacaoConsultaCadastro(
                        primeiroResultado.Valor!.IdentificadorIdentidade,
                        primeiroResultado.Valor.SegredoConsulta),
                    CancellationToken.None);
                Assert.True(consultaAutorizada.Sucesso);
                Assert.Equal(SituacaoCadastro.Pendente, consultaAutorizada.Valor!.Situacao);

                var consultaNegada = await consulta.Consultar(
                    new SolicitacaoConsultaCadastro(
                        primeiroResultado.Valor.IdentificadorIdentidade,
                        "segredo-incorreto"),
                    CancellationToken.None);
                Assert.False(consultaNegada.Sucesso);
                Assert.Equal(CategoriaErroAplicacao.FalhaPermanente, Assert.Single(consultaNegada.Erros).Categoria);
            }

            Assert.True(primeiroResultado.Sucesso);
            Assert.Equal(SituacaoCadastro.Pendente, primeiroResultado.Valor!.Situacao);

            using (var provedorReiniciado = CriarProvedor(
                caminhoCertificado,
                senhaCertificado,
                chaveHmac,
                "v2",
                chaveHmacNova))
            using (var escopo = provedorReiniciado.CreateScope())
            {
                var servicos = escopo.ServiceProvider;
                var servico = servicos.GetRequiredService<ServicoCadastroIdentidade>();
                var repeticao = await servico.Cadastrar(solicitacao, CancellationToken.None);

                Assert.True(repeticao.Sucesso);
                Assert.Equal(primeiroResultado.Valor.IdentificadorIdentidade, repeticao.Valor!.IdentificadorIdentidade);
                Assert.Equal(primeiroResultado.Valor.SegredoConsulta, repeticao.Valor.SegredoConsulta);
                Assert.Equal(SituacaoCadastro.Pendente, repeticao.Valor.Situacao);

                var conflito = await servico.Cadastrar(
                    solicitacao with { Senha = "senha-divergente" },
                    CancellationToken.None);
                Assert.False(conflito.Sucesso);
                Assert.Equal(CategoriaErroAplicacao.Conflito, Assert.Single(conflito.Erros).Categoria);

                var identificadorDuplicado = await servico.Cadastrar(
                    solicitacao with { ChaveIdempotencia = "outra-chave" },
                    CancellationToken.None);
                Assert.False(identificadorDuplicado.Sucesso);
                Assert.Equal(CategoriaErroAplicacao.Conflito, Assert.Single(identificadorDuplicado.Erros).Categoria);

                var identidade = await servicos.GetRequiredService<IRepositorioIdentidade>()
                    .ObterPorIdentificador(primeiroResultado.Valor.IdentificadorIdentidade, CancellationToken.None);
                Assert.NotNull(identidade);
                Assert.NotEqual(solicitacao.Senha, identidade.HashSenha);
                var verificacaoSenha = await servicos.GetRequiredService<IProtecaoCredenciais>()
                    .VerificarSenha(solicitacao.Senha, identidade.HashSenha, CancellationToken.None);
                Assert.True(verificacaoSenha.SenhaValida);
                Assert.True(await servicos.GetRequiredService<IProtecaoSegredoConsulta>()
                    .Verificar(primeiroResultado.Valor.SegredoConsulta,
                        (await servicos.GetRequiredService<IRepositorioCadastroIdentidade>()
                            .ObterPorChaveIdempotencia(solicitacao.ChaveIdempotencia, CancellationToken.None))!
                            .VerificadorSegredoConsulta,
                        CancellationToken.None));
            }
        }
        finally
        {
            Directory.Delete(diretorioCertificado, recursive: true);
        }

        await using var contextoVerificacao = new ContextoIdentidade(opcoesBanco);
        Assert.Equal(1, await contextoVerificacao.Identidades.CountAsync());
        Assert.Equal(1, await contextoVerificacao.RegistrosIdempotenciaCadastro.CountAsync());
        Assert.Equal(1, await contextoVerificacao.ChavesIdempotenciaAtivas.CountAsync());
        Assert.Equal(1, await contextoVerificacao.EventosCaixaSaida.CountAsync());
        Assert.NotEmpty(await contextoVerificacao.DataProtectionKeys.AsNoTracking().ToListAsync());
        Assert.Equal(SituacaoEventoCaixaSaida.Pendente,
            await contextoVerificacao.EventosCaixaSaida.Select(evento => evento.Situacao).SingleAsync());
    }

    private ServiceProvider CriarProvedor(
        string caminhoCertificado,
        string senhaCertificado,
        string chaveHmac,
        string versaoChaveAtiva = "v1",
        string? chaveHmacNova = null)
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        var valoresConfiguracao = new Dictionary<string, string?>
        {
            ["Seguranca:ImpressaoDigital:ChaveBase64"] = chaveHmac,
            ["Seguranca:ImpressaoDigital:VersaoChaveAtiva"] = versaoChaveAtiva,
            ["ProtecaoDados:NomeAplicacao"] = "Identidade.Testes.Integracao",
            ["ProtecaoDados:Certificado:Caminho"] = caminhoCertificado,
            ["ProtecaoDados:Certificado:Senha"] = senhaCertificado
        };
        if (!string.IsNullOrWhiteSpace(chaveHmacNova))
        {
            valoresConfiguracao["Seguranca:ImpressaoDigital:ChavesBase64:v2"] = chaveHmacNova;
        }

        var configuracao = new ConfigurationBuilder()
            .AddInMemoryCollection(valoresConfiguracao)
            .Build();

        RegistroDependenciasInfraestrutura.AdicionarInfraestruturaIdentidade(
            servicos,
            _banco.CadeiaConexao,
            configuracao,
            new AmbienteHospedagemTeste());
        servicos.AddScoped<IServicoProcessamentoCaixaSaida, ProcessamentoPendenteTeste>();
        servicos.AddScoped<ServicoCadastroIdentidade>();
        servicos.AddScoped<IServicoConsultaCadastro, ServicoConsultaCadastro>();

        return servicos.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    private sealed class AmbienteHospedagemTeste : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "Identidade.Infraestrutura.Testes";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class ProcessamentoPendenteTeste : IServicoProcessamentoCaixaSaida
    {
        public Task<Resultado<SituacaoCadastro>> ProcessarOperacaoSincrona(
            Guid identificadorOperacao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            return Task.FromResult(Resultado<SituacaoCadastro>.CriarSucesso(SituacaoCadastro.Pendente));
        }

        public Task<Resultado<int>> ProcessarPendentes(CancellationToken tokenCancelamento) =>
            Task.FromResult(Resultado<int>.CriarSucesso(0));
    }
}
