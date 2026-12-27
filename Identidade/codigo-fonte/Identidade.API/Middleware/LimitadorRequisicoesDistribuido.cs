using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Identidade.Aplicacao.Contratos;
using Identidade.API.Configuracao;
using Microsoft.AspNetCore.Mvc;

namespace Identidade.API.Middleware;

public sealed class LimitadorRequisicoesDistribuido(
    RequestDelegate proximo,
    OpcoesLimitesRequisicoes opcoes,
    IRegistroEventos registroEventos)
{
    private readonly RequestDelegate _proximo = proximo ?? throw new ArgumentNullException(nameof(proximo));
    private readonly OpcoesLimitesRequisicoes _opcoes = opcoes ?? throw new ArgumentNullException(nameof(opcoes));
    private readonly IRegistroEventos _registroEventos = registroEventos
        ?? throw new ArgumentNullException(nameof(registroEventos));

    public async Task InvokeAsync(
        HttpContext contexto,
        IRepositorioLimiteRequisicoes repositorio,
        TimeProvider relogio)
    {
        var politica = contexto.GetEndpoint()?.Metadata.GetMetadata<LimitarRequisicoesAttribute>();
        if (politica is null || HttpMethods.IsOptions(contexto.Request.Method))
        {
            await _proximo(contexto);
            return;
        }

        using var limiteTempo = CancellationTokenSource.CreateLinkedTokenSource(contexto.RequestAborted);
        limiteTempo.CancelAfter(TimeSpan.FromSeconds(_opcoes.TempoLimiteSegundos));

        try
        {
            var agora = relogio.GetUtcNow();
            var duracaoJanela = _opcoes.JanelaSegundos;
            var segundosUnix = agora.ToUnixTimeSeconds();
            var inicioJanela = DateTimeOffset.FromUnixTimeSeconds(
                segundosUnix / duracaoJanela * duracaoJanela);
            var fimJanela = inicioJanela.AddSeconds(duracaoJanela);
            var enderecoCliente = contexto.Connection.RemoteIpAddress?.MapToIPv6().ToString()
                ?? "endereco-desconhecido";
            var identificadorParticao = CalcularIdentificadorParticao(politica.Nome, enderecoCliente);

            var tentarNovamenteEm = await repositorio.TentarConsumir(
                identificadorParticao,
                inicioJanela.UtcDateTime,
                fimJanela.UtcDateTime,
                _opcoes.ObterLimite(politica.Nome),
                limiteTempo.Token);

            if (tentarNovamenteEm is null)
            {
                await _proximo(contexto);
                return;
            }

            var segundosAguardar = Math.Max(
                1,
                (int)Math.Ceiling((tentarNovamenteEm.Value - relogio.GetUtcNow()).TotalSeconds));
            contexto.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            contexto.Response.Headers.RetryAfter = segundosAguardar.ToString(CultureInfo.InvariantCulture);
            await EscreverProblema(
                contexto,
                StatusCodes.Status429TooManyRequests,
                "Limite de requisições excedido",
                "Aguarde antes de enviar outra solicitação.");
        }
        catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            _registroEventos.RegistrarAviso(
                nameof(LimitadorRequisicoesDistribuido),
                nameof(InvokeAsync),
                "A verificação distribuída do limite de requisições excedeu o tempo configurado.");
            await EscreverProblema(
                contexto,
                StatusCodes.Status503ServiceUnavailable,
                "Serviço temporariamente indisponível",
                "Não foi possível validar o limite de requisições.");
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(LimitadorRequisicoesDistribuido),
                nameof(InvokeAsync),
                "Não foi possível validar o limite distribuído de requisições.",
                excecao);
            await EscreverProblema(
                contexto,
                StatusCodes.Status503ServiceUnavailable,
                "Serviço temporariamente indisponível",
                "Não foi possível validar o limite de requisições.");
        }
    }

    private static string CalcularIdentificadorParticao(string politica, string enderecoCliente)
    {
        var dados = Encoding.UTF8.GetBytes($"Identidade.RateLimit.v1|{politica}|{enderecoCliente}");
        try
        {
            return Convert.ToHexString(SHA256.HashData(dados));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dados);
        }
    }

    private static async Task EscreverProblema(
        HttpContext contexto,
        int statusCode,
        string titulo,
        string detalhe)
    {
        contexto.Response.StatusCode = statusCode;
        contexto.Response.ContentType = "application/problem+json";
        await JsonSerializer.SerializeAsync(
            contexto.Response.Body,
            new ProblemDetails
            {
                Status = statusCode,
                Title = titulo,
                Detail = detalhe,
                Instance = contexto.Request.Path
            },
            cancellationToken: contexto.RequestAborted);
    }
}
