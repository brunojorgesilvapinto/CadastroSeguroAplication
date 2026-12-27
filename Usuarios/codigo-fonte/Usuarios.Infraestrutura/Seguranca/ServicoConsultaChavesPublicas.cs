using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Usuarios.Aplicacao;
using Usuarios.Aplicacao.Contratos;
using Usuarios.Aplicacao.Modelos;

namespace Usuarios.Infraestrutura.Seguranca;

public sealed class ServicoConsultaChavesPublicas : IConsultaChavesPublicas
{
    public const string NomeClienteHttp = "ConsultaChavesPublicasUsuarios";

    private const int IdadeMaximaCacheSegundos = 60;
    private readonly IHttpClientFactory _fabricaClientesHttp;
    private readonly OpcoesConsultaChavesPublicas _opcoes;
    private readonly IRegistroEventos _registroEventos;
    private readonly TimeProvider _relogio;
    private readonly SemaphoreSlim _bloqueioAtualizacao = new(1, 1);
    private ConjuntoChavesPublicas? _conjuntoCacheado;

    public ServicoConsultaChavesPublicas(
        IHttpClientFactory fabricaClientesHttp,
        OpcoesConsultaChavesPublicas opcoes,
        IRegistroEventos registroEventos,
        TimeProvider relogio)
    {
        _fabricaClientesHttp = fabricaClientesHttp ?? throw new ArgumentNullException(nameof(fabricaClientesHttp));
        _opcoes = opcoes ?? throw new ArgumentNullException(nameof(opcoes));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
    }

    public async Task<Resultado<ConjuntoChavesPublicas>> ConsultarAsync(
        bool forcarAtualizacao,
        CancellationToken tokenCancelamento)
    {
        tokenCancelamento.ThrowIfCancellationRequested();

        var conjuntoCacheado = _conjuntoCacheado;
        if (!forcarAtualizacao && conjuntoCacheado is not null && conjuntoCacheado.ValidoAteUtc > _relogio.GetUtcNow())
        {
            return Resultado<ConjuntoChavesPublicas>.CriarSucesso(conjuntoCacheado);
        }

        await _bloqueioAtualizacao.WaitAsync(tokenCancelamento);
        try
        {
            conjuntoCacheado = _conjuntoCacheado;
            if (!forcarAtualizacao && conjuntoCacheado is not null && conjuntoCacheado.ValidoAteUtc > _relogio.GetUtcNow())
            {
                return Resultado<ConjuntoChavesPublicas>.CriarSucesso(conjuntoCacheado);
            }

            return await BuscarChavesPublicas(tokenCancelamento);
        }
        finally
        {
            _bloqueioAtualizacao.Release();
        }
    }

    private async Task<Resultado<ConjuntoChavesPublicas>> BuscarChavesPublicas(
        CancellationToken tokenCancelamento)
    {
        try
        {
            using var cliente = _fabricaClientesHttp.CreateClient(NomeClienteHttp);
            using var requisicao = new HttpRequestMessage(HttpMethod.Get, _opcoes.Endereco);
            using var resposta = await cliente.SendAsync(
                requisicao,
                HttpCompletionOption.ResponseHeadersRead,
                tokenCancelamento);

            if (resposta.StatusCode != HttpStatusCode.OK)
            {
                var tentarNovamenteEmUtc = ObterRetryAfter(resposta);
                return CriarFalhaTransitoria(tentarNovamenteEmUtc);
            }

            await using var fluxo = await resposta.Content.ReadAsStreamAsync(tokenCancelamento);
            using var documentoJson = await JsonDocument.ParseAsync(
                fluxo,
                new JsonDocumentOptions { MaxDepth = 16 },
                tokenCancelamento);

            var chaves = LerChaves(documentoJson.RootElement);
            if (chaves.Count == 0)
            {
                throw new JsonException("O documento JWKS não contém chaves RSA RS256 utilizáveis.");
            }

            var agora = _relogio.GetUtcNow();
            var idadeCache = resposta.Headers.CacheControl?.MaxAge ?? TimeSpan.Zero;
            if (idadeCache < TimeSpan.Zero)
            {
                idadeCache = TimeSpan.Zero;
            }

            if (idadeCache > TimeSpan.FromSeconds(IdadeMaximaCacheSegundos))
            {
                idadeCache = TimeSpan.FromSeconds(IdadeMaximaCacheSegundos);
            }

            var conjunto = new ConjuntoChavesPublicas(chaves.AsReadOnly(), agora.Add(idadeCache));
            _conjuntoCacheado = conjunto;
            return Resultado<ConjuntoChavesPublicas>.CriarSucesso(conjunto);
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            _registroEventos.RegistrarAviso(
                nameof(ServicoConsultaChavesPublicas),
                nameof(BuscarChavesPublicas),
                "A consulta ao JWKS excedeu o tempo limite configurado.");
            return CriarFalhaTransitoria(AdicionarRetryAfterFallback());
        }
        catch (HttpRequestException)
        {
            _registroEventos.RegistrarAviso(
                nameof(ServicoConsultaChavesPublicas),
                nameof(BuscarChavesPublicas),
                "Não foi possível acessar o JWKS configurado.");
            return CriarFalhaTransitoria(AdicionarRetryAfterFallback());
        }
        catch (Exception excecao) when (excecao is JsonException or FormatException or CryptographicException or InvalidOperationException)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoConsultaChavesPublicas),
                nameof(BuscarChavesPublicas),
                "O documento JWKS não pôde ser validado.",
                excecao);
            return CriarFalhaTransitoria(AdicionarRetryAfterFallback());
        }
    }

    private static List<ChavePublicaRsa> LerChaves(JsonElement raiz)
    {
        if (raiz.ValueKind != JsonValueKind.Object
            || !raiz.TryGetProperty("keys", out var propriedadesChaves)
            || propriedadesChaves.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("O documento JWKS não contém a coleção keys esperada.");
        }

        var chaves = new List<ChavePublicaRsa>();
        var identificadores = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in propriedadesChaves.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("O documento JWKS contém uma chave inválida.");
            }

            if (item.TryGetProperty("d", out _)
                || item.TryGetProperty("p", out _)
                || item.TryGetProperty("q", out _)
                || item.TryGetProperty("dp", out _)
                || item.TryGetProperty("dq", out _)
                || item.TryGetProperty("qi", out _)
                || item.TryGetProperty("oth", out _))
            {
                throw new JsonException("O documento JWKS não pode publicar material de chave privada.");
            }

            var tipoChave = ObterTextoObrigatorio(item, "kty");
            var uso = ObterTextoObrigatorio(item, "use");
            var algoritmo = ObterTextoObrigatorio(item, "alg");
            var identificador = ObterTextoObrigatorio(item, "kid");
            var modulo = ObterTextoObrigatorio(item, "n");
            var expoente = ObterTextoObrigatorio(item, "e");

            if (!string.Equals(tipoChave, "RSA", StringComparison.Ordinal)
                || !string.Equals(uso, "sig", StringComparison.Ordinal)
                || !string.Equals(algoritmo, "RS256", StringComparison.Ordinal)
                || !identificadores.Add(identificador))
            {
                throw new JsonException("O documento JWKS contém tipo, uso, algoritmo ou kid inválido.");
            }

            using var chaveRsa = RSA.Create();
            chaveRsa.ImportParameters(new RSAParameters
            {
                Modulus = DecodificarBase64Url(modulo),
                Exponent = DecodificarBase64Url(expoente)
            });
            if (chaveRsa.KeySize < 2048)
            {
                throw new JsonException("A chave RSA publicada no JWKS é menor que 2048 bits.");
            }

            chaves.Add(new ChavePublicaRsa(identificador, modulo, expoente));
        }

        return chaves;
    }

    private static string ObterTextoObrigatorio(JsonElement objeto, string nome)
    {
        if (!objeto.TryGetProperty(nome, out var valor)
            || valor.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(valor.GetString()))
        {
            throw new JsonException($"A propriedade JWKS {nome} é obrigatória.");
        }

        return valor.GetString()!;
    }

    private static byte[] DecodificarBase64Url(string valor)
    {
        var base64 = valor.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - base64.Length % 4) % 4), '=');
        return Convert.FromBase64String(base64);
    }

    private DateTimeOffset? ObterRetryAfter(HttpResponseMessage resposta)
    {
        var retryAfter = resposta.Headers.RetryAfter;
        if (retryAfter?.Date is { } dataUtc)
        {
            return dataUtc.ToUniversalTime();
        }

        return retryAfter?.Delta is { } intervalo
            ? _relogio.GetUtcNow().Add(intervalo)
            : AdicionarRetryAfterFallback();
    }

    private DateTimeOffset AdicionarRetryAfterFallback() =>
        _relogio.GetUtcNow().AddSeconds(_opcoes.RetryAfterSegundos);

    private static Resultado<ConjuntoChavesPublicas> CriarFalhaTransitoria(DateTimeOffset? tentarNovamenteEmUtc) =>
        Resultado<ConjuntoChavesPublicas>.CriarFalha(
            new ErroAplicacao(
                CategoriaErroAplicacao.FalhaTransitoria,
                "JwksIndisponivel",
                "As chaves públicas de serviço não estão temporariamente disponíveis.",
                tentarNovamenteEmUtc));
}
