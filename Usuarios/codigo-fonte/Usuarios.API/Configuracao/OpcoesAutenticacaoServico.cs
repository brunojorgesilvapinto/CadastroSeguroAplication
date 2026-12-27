using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Usuarios.API.Configuracao;

internal sealed record OpcoesAutenticacaoServico(
    string EmissorEsperado,
    string AudienciaEsperada,
    string ClienteIdPermitido,
    Uri EnderecoJwks,
    int TempoLimiteJwksSegundos,
    int RetryAfterSegundos,
    int ToleranciaRelogioSegundos,
    bool PermitirHttpLocal)
{
    public static OpcoesAutenticacaoServico Carregar(
        IConfiguration configuracao,
        IHostEnvironment ambiente)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(ambiente);

        var emissor = ObterObrigatorio(configuracao, "AutenticacaoServico:Emissor");
        var audiencia = ObterObrigatorio(configuracao, "AutenticacaoServico:Audiencia");
        var clienteId = ObterObrigatorio(configuracao, "AutenticacaoServico:ClienteId");
        var enderecoConfigurado = ObterObrigatorio(configuracao, "AutenticacaoServico:EnderecoJwks");
        var permitirHttpLocal = configuracao.GetValue<bool>("AutenticacaoServico:PermitirHttpLocal");

        if (!Uri.TryCreate(enderecoConfigurado, UriKind.Absolute, out var enderecoJwks)
            || enderecoJwks.UserInfo.Length != 0
            || (enderecoJwks.Scheme != Uri.UriSchemeHttps && enderecoJwks.Scheme != Uri.UriSchemeHttp))
        {
            throw new InvalidOperationException(
                "AutenticacaoServico:EnderecoJwks deve ser uma URL HTTP(S) absoluta sem credenciais.");
        }

        if (enderecoJwks.Scheme == Uri.UriSchemeHttp
            && (!ambiente.IsDevelopment() || !permitirHttpLocal || !enderecoJwks.IsLoopback))
        {
            throw new InvalidOperationException(
                "HTTP para JWKS só é permitido em Development, com opt-in explícito e destino loopback.");
        }

        var tempoLimite = configuracao.GetValue<int?>("AutenticacaoServico:TempoLimiteJwksSegundos") ?? 5;
        var retryAfter = configuracao.GetValue<int?>("AutenticacaoServico:RetryAfterSegundos") ?? 5;
        var toleranciaRelogio = configuracao.GetValue<int?>("AutenticacaoServico:ToleranciaRelogioSegundos") ?? 60;
        if (tempoLimite is < 1 or > 10)
        {
            throw new InvalidOperationException("AutenticacaoServico:TempoLimiteJwksSegundos deve estar entre 1 e 10.");
        }

        if (retryAfter is < 1 or > 60)
        {
            throw new InvalidOperationException("AutenticacaoServico:RetryAfterSegundos deve estar entre 1 e 60.");
        }

        if (toleranciaRelogio is < 0 or > 120)
        {
            throw new InvalidOperationException("AutenticacaoServico:ToleranciaRelogioSegundos deve estar entre 0 e 120.");
        }

        return new OpcoesAutenticacaoServico(
            emissor,
            audiencia,
            clienteId,
            enderecoJwks,
            tempoLimite,
            retryAfter,
            toleranciaRelogio,
            permitirHttpLocal);
    }

    private static string ObterObrigatorio(IConfiguration configuracao, string chave)
    {
        var valor = configuracao[chave];
        if (string.IsNullOrWhiteSpace(valor))
        {
            throw new InvalidOperationException($"A configuração externa {chave} é obrigatória.");
        }

        return valor;
    }
}
