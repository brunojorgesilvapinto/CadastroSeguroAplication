using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Identidade.Aplicacao.Modelos;
using Microsoft.Extensions.Configuration;

namespace Identidade.Infraestrutura.Seguranca;

internal sealed class FonteChaveTokenAcesso(IConfiguration configuracao)
{
    private readonly IConfiguration _configuracao = configuracao
        ?? throw new ArgumentNullException(nameof(configuracao));

    public ChaveAssinaturaTokenAcesso AbrirChaveAssinatura()
    {
        var caminho = ObterObrigatorio("Autenticacao:TokenAcesso:ChavePrivada:CaminhoArquivo");
        var identificador = ObterObrigatorio("Autenticacao:TokenAcesso:ChavePrivada:Kid");
        var emissor = _configuracao["Autenticacao:TokenAcesso:Emissor"] ?? "Identidade";
        var audiencia = _configuracao["Autenticacao:TokenAcesso:Audiencia"] ?? "AplicacaoCadastro";
        var duracaoSegundos = _configuracao.GetValue<int?>("Autenticacao:TokenAcesso:DuracaoSegundos") ?? 900;

        if (duracaoSegundos is < 1 or > 900)
        {
            throw new InvalidOperationException("A duração do token de acesso deve estar entre 1 e 900 segundos.");
        }

        var chave = CarregarChavePrivada(caminho);
        if (chave.KeySize < 2048)
        {
            chave.Dispose();
            throw new InvalidOperationException("A chave RSA do token de acesso deve ter pelo menos 2048 bits.");
        }

        return new ChaveAssinaturaTokenAcesso(chave, identificador, emissor, audiencia, duracaoSegundos);
    }

    public IReadOnlyList<ChavePublicaJwks> CriarChavesPublicas()
    {
        var caminhoAtual = _configuracao["Autenticacao:TokenAcesso:ChavePrivada:CaminhoArquivo"];
        var identificadorAtual = _configuracao["Autenticacao:TokenAcesso:ChavePrivada:Kid"];
        if (string.IsNullOrWhiteSpace(caminhoAtual) && string.IsNullOrWhiteSpace(identificadorAtual))
        {
            return Array.Empty<ChavePublicaJwks>();
        }

        if (string.IsNullOrWhiteSpace(caminhoAtual) || string.IsNullOrWhiteSpace(identificadorAtual))
        {
            throw new InvalidOperationException("A chave ativa do token de acesso deve ter caminho e Kid configurados.");
        }

        var identificadores = new HashSet<string>(StringComparer.Ordinal) { identificadorAtual };
        var chaves = new List<ChavePublicaJwks>();
        using (var chaveAtual = CarregarChavePrivada(caminhoAtual))
        {
            chaves.Add(CriarJwk(chaveAtual, identificadorAtual));
        }

        foreach (var chaveAnterior in _configuracao
                     .GetSection("Autenticacao:TokenAcesso:ChavesPublicasAnteriores")
                     .GetChildren())
        {
            var identificador = chaveAnterior["Kid"];
            var caminho = chaveAnterior["CaminhoArquivo"];
            if (string.IsNullOrWhiteSpace(identificador) || string.IsNullOrWhiteSpace(caminho))
            {
                throw new InvalidOperationException("Cada chave pública anterior do token de acesso exige Kid e CaminhoArquivo.");
            }

            if (!identificadores.Add(identificador))
            {
                throw new InvalidOperationException("Os identificadores de chave do token de acesso devem ser únicos.");
            }

            using var chave = CarregarChavePublica(caminho);
            chaves.Add(CriarJwk(chave, identificador));
        }

        return chaves.AsReadOnly();
    }

    private string ObterObrigatorio(string chave)
    {
        var valor = _configuracao[chave];
        if (string.IsNullOrWhiteSpace(valor))
        {
            throw new InvalidOperationException($"A configuração externa {chave} é obrigatória para emitir tokens de acesso.");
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
            throw new InvalidOperationException("O arquivo de validação deve conter somente a chave pública.");
        }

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

    private static ChavePublicaJwks CriarJwk(RSA chave, string identificador)
    {
        if (chave.KeySize < 2048)
        {
            throw new InvalidOperationException("A chave RSA do token de acesso deve ter pelo menos 2048 bits.");
        }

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

internal sealed class ChaveAssinaturaTokenAcesso(
    RSA chave,
    string identificador,
    string emissor,
    string audiencia,
    int duracaoSegundos) : IDisposable
{
    public RSA Chave { get; } = chave;

    public string Identificador { get; } = identificador;

    public string Emissor { get; } = emissor;

    public string Audiencia { get; } = audiencia;

    public int DuracaoSegundos { get; } = duracaoSegundos;

    public void Dispose() => Chave.Dispose();
}
