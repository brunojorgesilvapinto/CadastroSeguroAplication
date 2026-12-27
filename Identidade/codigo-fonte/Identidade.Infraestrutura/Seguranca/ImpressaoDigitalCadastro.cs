using System.Security.Cryptography;
using System.Text.Json;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;
using Microsoft.Extensions.Options;

namespace Identidade.Infraestrutura.Seguranca;

public sealed class ImpressaoDigitalCadastro : IImpressaoDigitalCadastro, IDisposable
{
    private readonly Dictionary<string, byte[]> _chaves;

    public string VersaoChaveAtiva { get; }

    public ImpressaoDigitalCadastro(IOptions<OpcoesImpressaoDigitalCadastro> opcoes)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        opcoes.Value.Validar();
        VersaoChaveAtiva = opcoes.Value.VersaoChaveAtiva;
        _chaves = opcoes.Value.ChavesBase64.ToDictionary(
            par => par.Key,
            par => Convert.FromBase64String(par.Value),
            StringComparer.Ordinal);

        if (!_chaves.ContainsKey("v1")
            && !string.IsNullOrWhiteSpace(opcoes.Value.ChaveBase64))
        {
            _chaves.Add("v1", Convert.FromBase64String(opcoes.Value.ChaveBase64));
        }
    }

    public Task<string> Gerar(SolicitacaoCadastroIdentidade solicitacao, CancellationToken tokenCancelamento)
        => Gerar(solicitacao, VersaoChaveAtiva, tokenCancelamento);

    public Task<string> Gerar(
        SolicitacaoCadastroIdentidade solicitacao,
        string versaoChave,
        CancellationToken tokenCancelamento)
    {
        tokenCancelamento.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(solicitacao);
        if (!_chaves.TryGetValue(versaoChave, out var chave))
        {
            throw new InvalidOperationException($"A chave HMAC da versão '{versaoChave}' não está disponível.");
        }

        using var fluxo = new MemoryStream();
        using (var escritor = new Utf8JsonWriter(fluxo))
        {
            escritor.WriteStartObject();
            escritor.WriteNumber("Versao", 1);
            escritor.WriteString(
                "IdentificadorAcesso",
                ContaIdentidade.NormalizarIdentificadorAcesso(solicitacao.IdentificadorAcesso));
            escritor.WriteString("Senha", solicitacao.Senha);
            escritor.WriteEndObject();
        }

        var conteudoCanonico = fluxo.ToArray();
        try
        {
            var impressao = HMACSHA256.HashData(chave, conteudoCanonico);
            return Task.FromResult(Convert.ToHexString(impressao));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(conteudoCanonico);
            if (fluxo.TryGetBuffer(out var buffer))
            {
                CryptographicOperations.ZeroMemory(buffer.AsSpan());
            }
        }
    }

    public void Dispose()
    {
        foreach (var chave in _chaves.Values)
        {
            CryptographicOperations.ZeroMemory(chave);
        }
    }
}
