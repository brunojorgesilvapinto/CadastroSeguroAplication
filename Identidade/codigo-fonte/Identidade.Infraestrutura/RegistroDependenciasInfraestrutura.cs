using Identidade.Aplicacao.Contratos;
using Identidade.Infraestrutura.Persistencia;
using Identidade.Infraestrutura.Persistencia.Repositorios;
using Identidade.Infraestrutura.Seguranca;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using System.Security.Cryptography.X509Certificates;

namespace Identidade.Infraestrutura;

public static class RegistroDependenciasInfraestrutura
{
    public static IServiceCollection AdicionarInfraestruturaIdentidade(
        this IServiceCollection servicos,
        string conexao,
        IConfiguration configuracao,
        IHostEnvironment ambiente)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(ambiente);

        RegistroDependenciasPersistencia.AdicionarPersistenciaIdentidade(servicos, conexao);
        servicos.AddSingleton<IRegistroEventos, RegistroEventos>();
        servicos.AddSingleton<IPasswordHasher<object>, PasswordHasher<object>>();
        servicos.AddScoped<IProtecaoCredenciais, ProtecaoCredenciais>();
        servicos.AddSingleton<IImpressaoDigitalCadastro, ImpressaoDigitalCadastro>();
        servicos.AddScoped<IProtecaoSegredoConsulta, ProtecaoSegredoConsulta>();
        servicos.AddScoped<IRepositorioProcessamentoCaixaSaida>(provedor =>
            provedor.GetRequiredService<RepositorioIdentidade>());
        servicos.AddScoped<IRepositorioDisponibilidadeBanco>(provedor =>
            provedor.GetRequiredService<RepositorioIdentidade>());
        servicos.AddScoped<IRepositorioTokensRenovacao, RepositorioTokensRenovacao>();
        servicos.AddScoped<IRepositorioLimiteRequisicoes, RepositorioLimiteRequisicoes>();
        servicos.AddSingleton(provedor => new FonteChavesJwt(
            provedor.GetRequiredService<IConfiguration>()));
        servicos.AddSingleton(provedor => new FonteChaveTokenAcesso(
            provedor.GetRequiredService<IConfiguration>()));
        servicos.AddScoped<IEmissorTokens>(provedor => new EmissorTokens(
            provedor.GetRequiredService<FonteChaveTokenAcesso>(),
            provedor.GetRequiredService<IConfiguration>(),
            provedor.GetRequiredService<IRegistroEventos>(),
            provedor.GetRequiredService<TimeProvider>()));
        servicos.AddScoped<IConsultaChavesPublicas>(provedor => new ServicoConsultaChavesPublicas(
            provedor.GetRequiredService<FonteChavesJwt>(),
            provedor.GetRequiredService<FonteChaveTokenAcesso>(),
            provedor.GetRequiredService<IRegistroEventos>()));

        servicos.AddOptions<OpcoesIntegracaoHttpUsuarios>()
            .Bind(configuracao.GetSection("Usuarios"))
            .Validate(opcoes => ValidarOpcoesHttpUsuarios(opcoes, ambiente),
                "A configuração de HTTP para Usuários é inválida para o ambiente atual.")
            .ValidateOnStart();

        var nomeClienteUsuarios = typeof(IIntegracaoHttpUsuarios).Name;
        servicos.AddHttpClient(nomeClienteUsuarios, (provedor, cliente) =>
        {
            var opcoes = provedor.GetRequiredService<IOptions<OpcoesIntegracaoHttpUsuarios>>().Value;
            cliente.Timeout = TimeSpan.FromSeconds(opcoes.TempoLimiteSegundos);
        });
        servicos.AddTransient<IIntegracaoHttpUsuarios>(provedor => new IntegracaoHttpUsuarios(
            provedor.GetRequiredService<IHttpClientFactory>().CreateClient(nomeClienteUsuarios),
            provedor.GetRequiredService<IOptions<OpcoesIntegracaoHttpUsuarios>>().Value,
            provedor.GetRequiredService<IHostEnvironment>(),
            provedor.GetRequiredService<IRegistroEventos>(),
            provedor.GetRequiredService<FonteChavesJwt>()));

        servicos.AddOptions<OpcoesImpressaoDigitalCadastro>()
            .Bind(configuracao.GetSection("Seguranca:ImpressaoDigital"))
            .Validate(ChaveHmacValida, "A chave HMAC deve ser Base64 e conter ao menos 256 bits.")
            .ValidateOnStart();

        var nomeAplicacao = configuracao["ProtecaoDados:NomeAplicacao"];
        if (string.IsNullOrWhiteSpace(nomeAplicacao))
        {
            throw new InvalidOperationException("A configuração ProtecaoDados:NomeAplicacao é obrigatória.");
        }

        var certificados = CarregarCertificados(configuracao);
        foreach (var certificado in certificados)
        {
            servicos.AddSingleton(certificado);
        }

        var protecao = servicos.AddDataProtection()
            .SetApplicationName(nomeAplicacao)
            .ProtectKeysWithCertificate(certificados[0]);

        if (certificados.Count > 1)
        {
            protecao.UnprotectKeysWithAnyCertificate(certificados.ToArray());
        }

        if (ambiente.IsDevelopment())
        {
            var diretorioChaves = configuracao["ProtecaoDados:DiretorioChavesLocal"];
            if (string.IsNullOrWhiteSpace(diretorioChaves))
            {
                var dadosLocais = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrWhiteSpace(dadosLocais))
                {
                    throw new InvalidOperationException("Não foi possível determinar o diretório local persistente para as chaves.");
                }

                diretorioChaves = Path.Combine(dadosLocais, "AplicacaoCadastro", "Identidade", "ChavesProtecao");
            }

            Directory.CreateDirectory(diretorioChaves);
            protecao.PersistKeysToFileSystem(new DirectoryInfo(diretorioChaves));
        }
        else
        {
            protecao.PersistKeysToDbContext<ContextoIdentidade>();
        }

        return servicos;
    }

    private static bool ChaveHmacValida(OpcoesImpressaoDigitalCadastro opcoes)
    {
        try
        {
            opcoes.Validar();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static bool ValidarOpcoesHttpUsuarios(
        OpcoesIntegracaoHttpUsuarios opcoes,
        IHostEnvironment ambiente)
    {
        try
        {
            opcoes.Validar(ambiente);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static List<X509Certificate2> CarregarCertificados(IConfiguration configuracao)
    {
        var certificados = new List<X509Certificate2>();
        var caminhoAtual = configuracao["ProtecaoDados:Certificado:Caminho"];
        var senhaAtual = configuracao["ProtecaoDados:Certificado:Senha"];
        if (string.IsNullOrWhiteSpace(caminhoAtual) || string.IsNullOrWhiteSpace(senhaAtual))
        {
            throw new InvalidOperationException(
                "Configure o caminho e a senha externa do certificado de proteção de dados.");
        }

        certificados.Add(CarregarCertificado(caminhoAtual, senhaAtual, validarVigencia: true));

        foreach (var certificadoAnterior in configuracao
                     .GetSection("ProtecaoDados:CertificadosAnteriores")
                     .Get<List<ConfiguracaoCertificadoProtecao>>() ?? [])
        {
            if (string.IsNullOrWhiteSpace(certificadoAnterior.Caminho)
                || string.IsNullOrWhiteSpace(certificadoAnterior.Senha))
            {
                throw new InvalidOperationException(
                    "Cada certificado anterior deve ter caminho e senha configurados externamente.");
            }

            certificados.Add(CarregarCertificado(
                certificadoAnterior.Caminho,
                certificadoAnterior.Senha,
                validarVigencia: false));
        }

        return certificados;
    }

    private static X509Certificate2 CarregarCertificado(string caminho, string senha, bool validarVigencia)
    {
        var certificado = X509CertificateLoader.LoadPkcs12FromFile(caminho, senha);
        var agoraUtc = DateTime.UtcNow;
        if (!certificado.HasPrivateKey
            || (validarVigencia
                && (certificado.NotBefore.ToUniversalTime() > agoraUtc
                    || certificado.NotAfter.ToUniversalTime() <= agoraUtc)))
        {
            certificado.Dispose();
            throw new InvalidOperationException(
                "O certificado atual de proteção de dados precisa estar vigente e incluir a chave privada.");
        }

        return certificado;
    }

    private sealed class ConfiguracaoCertificadoProtecao
    {
        public string Caminho { get; set; } = string.Empty;

        public string Senha { get; set; } = string.Empty;
    }
}
