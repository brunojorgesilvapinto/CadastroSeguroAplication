using System.Diagnostics;

namespace Gateway.API.Middleware;

internal sealed class MiddlewareRegistroRequisicoes
{
    private readonly RequestDelegate _proximo;
    private readonly ILogger<MiddlewareRegistroRequisicoes> _registrador;

    public MiddlewareRegistroRequisicoes(
        RequestDelegate proximo,
        ILogger<MiddlewareRegistroRequisicoes> registrador)
    {
        _proximo = proximo ?? throw new ArgumentNullException(nameof(proximo));
        _registrador = registrador ?? throw new ArgumentNullException(nameof(registrador));
    }

    public async Task InvokeAsync(HttpContext contexto)
    {
        var cronometro = Stopwatch.StartNew();

        try
        {
            await _proximo(contexto);
        }
        finally
        {
            cronometro.Stop();
            var idRastreamento = Activity.Current?.TraceId.ToString() ?? "indisponível";
            var codigoStatus = contexto.Response.StatusCode;
            const string mensagem =
                "[MiddlewareRegistroRequisicoes.InvokeAsync] Requisição HTTP concluída com status {CodigoStatus} em {DuracaoMs} ms. Identificador de rastreamento {IdentificadorRastreamento}.";

            if (codigoStatus >= StatusCodes.Status500InternalServerError)
            {
                _registrador.LogWarning(
                    mensagem,
                    codigoStatus,
                    cronometro.ElapsedMilliseconds,
                    idRastreamento);
            }
            else
            {
                _registrador.LogInformation(
                    mensagem,
                    codigoStatus,
                    cronometro.ElapsedMilliseconds,
                    idRastreamento);
            }
        }
    }
}
