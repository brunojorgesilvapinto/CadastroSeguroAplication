namespace Identidade.Infraestrutura.Seguranca;

public sealed class OpcoesImpressaoDigitalCadastro
{
    public string ChaveBase64 { get; set; } = string.Empty;

    public string VersaoChaveAtiva { get; set; } = "v1";

    public Dictionary<string, string> ChavesBase64 { get; set; } = new(StringComparer.Ordinal);

    public void Validar()
    {
        if (!VersaoValida(VersaoChaveAtiva))
        {
            throw new InvalidOperationException("A versão ativa da chave HMAC não é válida.");
        }

        foreach (var (versao, chaveBase64) in ChavesBase64)
        {
            if (!VersaoValida(versao) || !ChaveValida(chaveBase64))
            {
                throw new InvalidOperationException("A configuração de chaves HMAC contém uma versão ou chave inválida.");
            }
        }

        if (!string.IsNullOrWhiteSpace(ChaveBase64) && !ChaveValida(ChaveBase64))
        {
            throw new InvalidOperationException("A chave HMAC legada deve ser Base64 e conter ao menos 256 bits.");
        }

        if (!ChavesBase64.ContainsKey(VersaoChaveAtiva)
            && !(VersaoChaveAtiva == "v1" && !string.IsNullOrWhiteSpace(ChaveBase64)))
        {
            throw new InvalidOperationException("A chave HMAC ativa não está configurada.");
        }

        if (ChavesBase64.TryGetValue("v1", out var chaveV1)
            && !string.IsNullOrWhiteSpace(ChaveBase64)
            && !string.Equals(chaveV1, ChaveBase64, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("A configuração da chave HMAC v1 está ambígua.");
        }
    }

    public string ObterChaveBase64(string versao)
    {
        if (ChavesBase64.TryGetValue(versao, out var chave))
        {
            return chave;
        }

        if (versao == "v1" && !string.IsNullOrWhiteSpace(ChaveBase64))
        {
            return ChaveBase64;
        }

        throw new InvalidOperationException($"A chave HMAC da versão '{versao}' não está disponível.");
    }

    private static bool VersaoValida(string versao) =>
        !string.IsNullOrWhiteSpace(versao)
        && versao.Length <= 32
        && versao.All(caractere => char.IsAsciiLetterOrDigit(caractere) || caractere is '-' or '_' or '.');

    private static bool ChaveValida(string? chaveBase64)
    {
        if (string.IsNullOrWhiteSpace(chaveBase64))
        {
            return false;
        }

        try
        {
            return Convert.FromBase64String(chaveBase64).Length >= 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
