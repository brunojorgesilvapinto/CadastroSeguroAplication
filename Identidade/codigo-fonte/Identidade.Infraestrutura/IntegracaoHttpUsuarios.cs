using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Infraestrutura.Seguranca;
using Microsoft.Extensions.Hosting;

namespace Identidade.Infraestrutura;

internal sealed class IntegracaoHttpUsuarios : IIntegracaoHttpUsuarios
{
    private readonly HttpClient _clienteHttp;
    private readonly OpcoesIntegracaoHttpUsuarios _opcoes;
    private readonly IHostEnvironment _ambiente;
    private readonly EmissorTokenServico _emissorToken;
    private readonly IRegistroEventos _registroEventos;

    internal IntegracaoHttpUsuarios(
        HttpClient clienteHttp,
        OpcoesIntegracaoHttpUsuarios opcoes,
        IHostEnvironment ambiente,
        IRegistroEventos registroEventos,
        FonteChavesJwt fonteChaves)
    {
        _clienteHttp = clienteHttp ?? throw new ArgumentNullException(nameof(clienteHttp));
        _opcoes = opcoes ?? throw new ArgumentNullException(nameof(opcoes));
        _ambiente = ambiente ?? throw new ArgumentNullException(nameof(ambiente));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
        _emissorToken = new EmissorTokenServico(fonteChaves);
    }

    public async Task<Resultado<bool>> CriarPerfil(
        SolicitacaoCriacaoPerfil solicitacao,
        CancellationToken tokenCancelamento)
    {
        try
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(solicitacao);

            _opcoes.Validar(_ambiente);
            if (string.IsNullOrWhiteSpace(_opcoes.EnderecoBase)
                || !Uri.TryCreate(_opcoes.EnderecoBase, UriKind.Absolute, out var enderecoBase))
            {
                throw new InvalidOperationException("A configuração externa Usuarios:EnderecoBase é obrigatória para usar a integração.");
            }

            var baseNormalizada = new Uri(enderecoBase.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
            var enderecoRecurso = new Uri(baseNormalizada, "api/v1/usuarios");
            var tokenServico = _emissorToken.Emitir();
            using var requisicao = new HttpRequestMessage(HttpMethod.Post, enderecoRecurso);
            requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenServico);
            requisicao.Headers.Add("Idempotency-Key", solicitacao.IdentificadorOperacao.ToString("D"));
            requisicao.Content = JsonContent.Create(new RequisicaoCriacaoPerfil(solicitacao.IdentificadorIdentidade));

            using var resposta = await _clienteHttp.SendAsync(
                requisicao,
                HttpCompletionOption.ResponseHeadersRead,
                tokenCancelamento);

            return MapearResposta(resposta);
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(IntegracaoHttpUsuarios),
                nameof(CriarPerfil),
                "A chamada à API de Usuários excedeu o tempo limite.",
                excecao);
            return CriarFalha(
                CategoriaErroAplicacao.FalhaTransitoria,
                "TempoLimiteApiUsuarios",
                "A API de Usuários não respondeu dentro do tempo limite.");
        }
        catch (HttpRequestException excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(IntegracaoHttpUsuarios),
                nameof(CriarPerfil),
                "Não foi possível estabelecer comunicação com a API de Usuários.",
                excecao);
            return CriarFalha(
                CategoriaErroAplicacao.FalhaTransitoria,
                "FalhaComunicacaoApiUsuarios",
                "A API de Usuários está temporariamente indisponível.");
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(IntegracaoHttpUsuarios),
                nameof(CriarPerfil),
                "Não foi possível preparar a solicitação à API de Usuários.",
                excecao);
            return CriarFalha(
                CategoriaErroAplicacao.Interna,
                "FalhaIntegracaoApiUsuarios",
                "Não foi possível processar a integração com a API de Usuários.");
        }
    }

    private static Resultado<bool> MapearResposta(HttpResponseMessage resposta)
    {
        if (resposta.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK)
        {
            return Resultado<bool>.CriarSucesso(true);
        }

        var codigo = (int)resposta.StatusCode;
        if (resposta.StatusCode == HttpStatusCode.BadRequest)
        {
            return CriarFalha(
                CategoriaErroAplicacao.Validacao,
                "ValidacaoApiUsuarios",
                "A API de Usuários rejeitou os dados da solicitação.");
        }

        if (resposta.StatusCode == HttpStatusCode.Conflict)
        {
            return CriarFalha(
                CategoriaErroAplicacao.Conflito,
                "ConflitoIdempotenciaApiUsuarios",
                "A API de Usuários identificou um conflito na operação.");
        }

        if (resposta.StatusCode == HttpStatusCode.RequestTimeout
            || resposta.StatusCode == HttpStatusCode.TooManyRequests
            || codigo >= 500)
        {
            var tentarNovamenteEmUtc = ObterRetryAfter(resposta);
            return CriarFalha(
                CategoriaErroAplicacao.FalhaTransitoria,
                "FalhaTransitoriaApiUsuarios",
                "A API de Usuários está temporariamente indisponível.",
                tentarNovamenteEmUtc);
        }

        return CriarFalha(
            CategoriaErroAplicacao.FalhaPermanente,
            "FalhaPermanenteApiUsuarios",
            "A API de Usuários não aceitou a operação.");
    }

    private static DateTimeOffset? ObterRetryAfter(HttpResponseMessage resposta)
    {
        var retryAfter = resposta.Headers.RetryAfter;
        if (retryAfter?.Date is { } dataUtc)
        {
            return dataUtc.ToUniversalTime();
        }

        return retryAfter?.Delta is { } intervalo
            ? DateTimeOffset.UtcNow.Add(intervalo)
            : null;
    }

    private static Resultado<bool> CriarFalha(
        CategoriaErroAplicacao categoria,
        string codigo,
        string mensagem,
        DateTimeOffset? tentarNovamenteEmUtc = null) =>
        Resultado<bool>.CriarFalha(new ErroAplicacao(categoria, codigo, mensagem, tentarNovamenteEmUtc));

    private sealed record RequisicaoCriacaoPerfil(
        [property: JsonPropertyName("IdentidadeId")] Guid IdentidadeId);
}
