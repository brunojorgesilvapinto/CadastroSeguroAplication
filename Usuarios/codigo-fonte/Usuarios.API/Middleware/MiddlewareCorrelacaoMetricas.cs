using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Usuarios.API.Middleware;

/// <summary>Propaga um identificador de rastreamento e mede requisições HTTP sem dados pessoais.</summary>
public sealed class MiddlewareCorrelacaoMetricas
{
    private static readonly Meter Medidor = new("AplicacaoCadastro.Usuarios", "1.0.0");
    private static readonly Counter<long> ContadorRequisicoes = Medidor.CreateCounter<long>("usuarios.requisicoes.http");
    private static readonly Histogram<double> DuracaoRequisicoes = Medidor.CreateHistogram<double>("usuarios.duracao.http", "ms");

    private readonly RequestDelegate _proximo;
    private readonly ILogger<MiddlewareCorrelacaoMetricas> _registro;

    /// <summary>Cria o middleware de correlação e métricas HTTP.</summary>
    /// <param name="proximo">Próximo componente do pipeline HTTP.</param>
    /// <param name="registro">Registrador estruturado para incluir o identificador no escopo.</param>
    public MiddlewareCorrelacaoMetricas(
        RequestDelegate proximo,
        ILogger<MiddlewareCorrelacaoMetricas> registro)
    {
        _proximo = proximo ?? throw new ArgumentNullException(nameof(proximo));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
    }

    /// <summary>Executa o pipeline com correlação e mede duração/status da resposta.</summary>
    /// <param name="contexto">Contexto HTTP da requisição atual.</param>
    /// <returns>Tarefa da execução do pipeline HTTP.</returns>
    public async Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var identificadorRastreamento = Activity.Current?.TraceId.ToString()
            ?? contexto.TraceIdentifier;
        var marcacaoInicial = Stopwatch.GetTimestamp();
        contexto.Response.Headers["X-Correlation-Id"] = identificadorRastreamento;
        using var escopo = _registro.BeginScope(
            new Dictionary<string, object?> { ["IdRastreamento"] = identificadorRastreamento });

        try
        {
            await _proximo(contexto);
        }
        finally
        {
            var rotulos = new TagList
            {
                { "http.method", NormalizarMetodo(contexto.Request.Method) },
                { "http.status_code", contexto.Response.StatusCode }
            };
            ContadorRequisicoes.Add(1, rotulos);
            DuracaoRequisicoes.Record(Stopwatch.GetElapsedTime(marcacaoInicial).TotalMilliseconds, rotulos);
        }
    }

    private static string NormalizarMetodo(string metodo) => metodo switch
    {
        "GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD" or "OPTIONS" => metodo,
        _ => "OTHER"
    };
}
