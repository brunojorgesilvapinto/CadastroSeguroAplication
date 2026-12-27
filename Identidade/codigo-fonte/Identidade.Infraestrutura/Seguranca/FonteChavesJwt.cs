using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using Identidade.Aplicacao.Modelos;
using Microsoft.Extensions.Configuration;

namespace Identidade.Infraestrutura.Seguranca;

internal sealed class FonteChavesJwt(IConfiguration configuracao)
{
    private readonly IConfiguration _configuracao = configuracao
        ?? throw new ArgumentNullException(nameof(configuracao));

    public ChaveAssinaturaJwt AbrirChaveAssinatura()
    {
        var caminho = ObterObrigatorio("Usuarios:Autenticacao:ChavePrivada:CaminhoArquivo");
        var identificador = ObterObrigatorio("Usuarios:Autenticacao:ChavePrivada:Kid");
        var emissor = ObterObrigatorio("Usuarios:Autenticacao:Emissor");
        var audiencia = ObterObrigatorio("Usuarios:Autenticacao:Audiencia");
        var clienteId = ObterObrigatorio("Usuarios:Autenticacao:ClienteId");
        var duracao = _configuracao.GetValue<int?>("Usuarios:Autenticacao:DuracaoTokenSegundos") ?? 300;

        if (duracao is < 1 or > 300)
        {
            throw new InvalidOperationException("A duração do token de serviço deve estar entre 1 e 300 segundos.");
        }

        var chave = CarregarChavePrivada(caminho);
        if (chave.KeySize < 2048)
        {
            chave.Dispose();
            throw new InvalidOperationException("A chave RSA de serviço deve ter pelo menos 2048 bits.");
        }

        return new ChaveAssinaturaJwt(chave, identificador, emissor, audiencia, clienteId, duracao);
    }

    public DocumentoChavesPublicas CriarDocumentoPublico()
    {
        using var chaveAtual = AbrirChaveAssinatura();
        var identificadores = new HashSet<string>(StringComparer.Ordinal)
        {
            chaveAtual.Identificador
        };
        var chaves = new List<ChavePublicaJwks>
        {
            ConverterParaChavePublica(chaveAtual.Chave, chaveAtual.Identificador)
        };

        foreach (var configuracao in _configuracao
                     .GetSection("Usuarios:Autenticacao:ChavesPublicasAnteriores")
                     .GetChildren())
        {
            var identificador = configuracao["Kid"];
            var caminho = configuracao["CaminhoArquivo"];
            if (string.IsNullOrWhiteSpace(identificador) || string.IsNullOrWhiteSpace(caminho))
            {
                throw new InvalidOperationException(
                    "Cada chave pública anterior precisa de Kid e CaminhoArquivo configurados.");
            }

            if (!identificadores.Add(identificador))
            {
                throw new InvalidOperationException("Os identificadores das chaves JWKS devem ser únicos.");
            }

            using var chaveAnterior = CarregarChavePublica(caminho);
            chaves.Add(ConverterParaChavePublica(chaveAnterior, identificador));
        }

        return new DocumentoChavesPublicas(chaves.AsReadOnly());
    }

    private string ObterObrigatorio(string chave)
    {
        var valor = _configuracao[chave];
        if (string.IsNullOrWhiteSpace(valor))
        {
            throw new InvalidOperationException($"A configuração externa {chave} é obrigatória para a integração.");
        }

        return valor;
    }

    private static RSA CarregarChavePrivada(string caminho)
    {
        var pem = LerPem(caminho);
        var chave = RSA.Create();
        try
        {
            chave.ImportFromPem(pem);
            return chave;
        }
        catch
        {
            chave.Dispose();
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(pem.AsSpan()));
        }
    }

    private static RSA CarregarChavePublica(string caminho)
    {
        var pem = File.ReadAllText(caminho);
        if (pem.Contains("PRIVATE KEY", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("O arquivo de chave anterior deve conter somente a chave pública.");
        }

        var chave = RSA.Create();
        try
        {
            chave.ImportFromPem(pem);
            if (chave.KeySize < 2048)
            {
                throw new InvalidOperationException("A chave pública RSA deve ter pelo menos 2048 bits.");
            }

            return chave;
        }
        catch
        {
            chave.Dispose();
            throw;
        }
    }

    private static char[] LerPem(string caminho)
    {
        var bytes = File.ReadAllBytes(caminho);
        try
        {
            return Encoding.UTF8.GetChars(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static ChavePublicaJwks ConverterParaChavePublica(RSA chave, string identificador)
    {
        var parametros = chave.ExportParameters(includePrivateParameters: false);
        return new ChavePublicaJwks(
            "RSA",
            "sig",
            "RS256",
            identificador,
            CodificarBase64Url(parametros.Modulus!),
            CodificarBase64Url(parametros.Exponent!));
    }

    private static string CodificarBase64Url(byte[] valor) =>
        Convert.ToBase64String(valor)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}

internal sealed class ChaveAssinaturaJwt(
    RSA chave,
    string identificador,
    string emissor,
    string audiencia,
    string clienteId,
    int duracaoSegundos) : IDisposable
{
    public RSA Chave { get; } = chave;

    public string Identificador { get; } = identificador;

    public string Emissor { get; } = emissor;

    public string Audiencia { get; } = audiencia;

    public string ClienteId { get; } = clienteId;

    public int DuracaoSegundos { get; } = duracaoSegundos;

    public void Dispose() => Chave.Dispose();
}
