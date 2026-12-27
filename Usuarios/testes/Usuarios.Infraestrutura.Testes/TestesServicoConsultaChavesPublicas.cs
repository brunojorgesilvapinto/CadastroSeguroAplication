using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Usuarios.Aplicacao;
using Usuarios.Aplicacao.Contratos;
using Usuarios.Infraestrutura.Seguranca;

namespace Usuarios.Infraestrutura.Testes;

public sealed class TestesServicoConsultaChavesPublicas
{
    [Fact]
    public async Task CacheRespeitaMaxAgeEAtualizacaoForcadaSubstituiDocumento()
    {
        using var chaveAntiga = RSA.Create(2048);
        using var chaveNova = RSA.Create(2048);
        using var manipulador = new ManipuladorHttpFalso(
            CriarRespostaJwks(chaveAntiga, "kid-antigo"),
            CriarRespostaJwks(chaveNova, "kid-novo"));
        var servico = CriarServico(manipulador);

        var primeiro = await servico.ConsultarAsync(false, CancellationToken.None);
        var cacheado = await servico.ConsultarAsync(false, CancellationToken.None);
        Assert.Equal(1, manipulador.QuantidadeChamadas);
        var atualizado = await servico.ConsultarAsync(true, CancellationToken.None);

        Assert.True(primeiro.Sucesso);
        Assert.True(cacheado.Sucesso);
        Assert.True(atualizado.Sucesso);
        Assert.Equal(2, manipulador.QuantidadeChamadas);
        Assert.Equal("kid-novo", Assert.Single(atualizado.Valor!.Chaves).IdentificadorChave);
    }

    [Fact]
    public async Task CacheExpiradoBuscaNovamenteEJwksPodeConterChavesSobrepostas()
    {
        using var chaveAntiga = RSA.Create(2048);
        using var chaveNova = RSA.Create(2048);
        using var manipulador = new ManipuladorHttpFalso(
            CriarRespostaJwks(chaveAntiga, "kid-antigo"),
            CriarRespostaJwks(chaveAntiga, "kid-antigo", chaveNova, "kid-novo"));
        var relogio = new RelogioTeste(DateTimeOffset.UtcNow);
        var servico = CriarServico(manipulador, relogio);

        var primeira = await servico.ConsultarAsync(false, CancellationToken.None);
        relogio.Avançar(TimeSpan.FromSeconds(61));
        var atualizada = await servico.ConsultarAsync(false, CancellationToken.None);

        Assert.True(primeira.Sucesso);
        Assert.True(atualizada.Sucesso);
        Assert.Equal(2, manipulador.QuantidadeChamadas);
        Assert.Equal(2, atualizada.Valor!.Chaves.Count);
    }

    [Fact]
    public async Task IndisponibilidadePropagaRetryAfterComoFalhaTransitoria()
    {
        using var resposta = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        resposta.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(20));
        using var manipulador = new ManipuladorHttpFalso(resposta);
        var servico = CriarServico(manipulador);

        var resultado = await servico.ConsultarAsync(false, CancellationToken.None);

        Assert.False(resultado.Sucesso);
        var erro = Assert.Single(resultado.Erros);
        Assert.Equal(CategoriaErroAplicacao.FalhaTransitoria, erro.Categoria);
        Assert.NotNull(erro.TentarNovamenteEmUtc);
        Assert.InRange((erro.TentarNovamenteEmUtc.Value - DateTimeOffset.UtcNow).TotalSeconds, 15, 21);
    }

    [Fact]
    public async Task DocumentoComMaterialPrivadoEhRejeitado()
    {
        using var chave = RSA.Create(2048);
        using var resposta = CriarRespostaJwks(chave, "kid-teste", incluirPrivada: true);
        using var manipulador = new ManipuladorHttpFalso(resposta);
        var servico = CriarServico(manipulador);

        var resultado = await servico.ConsultarAsync(false, CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.FalhaTransitoria, Assert.Single(resultado.Erros).Categoria);
    }

    [Fact]
    public async Task DocumentoSemKidUnicoEhRejeitado()
    {
        using var chaveUm = RSA.Create(2048);
        using var chaveDois = RSA.Create(2048);
        using var resposta = CriarRespostaJwks(chaveUm, "kid-repetido", chaveDois, "kid-repetido");
        using var manipulador = new ManipuladorHttpFalso(resposta);
        var servico = CriarServico(manipulador);

        var resultado = await servico.ConsultarAsync(false, CancellationToken.None);

        Assert.False(resultado.Sucesso);
        Assert.Equal(CategoriaErroAplicacao.FalhaTransitoria, Assert.Single(resultado.Erros).Categoria);
    }

    private static ServicoConsultaChavesPublicas CriarServico(
        ManipuladorHttpFalso manipulador,
        TimeProvider? relogio = null) =>
        new(
            new FabricaHttpFalsa(manipulador),
            new OpcoesConsultaChavesPublicas(new Uri("https://jwks-teste.invalid/.well-known/jwks.json"), 5, 5),
            new RegistroEventosFalso(),
            relogio ?? TimeProvider.System);

    private static HttpResponseMessage CriarRespostaJwks(
        RSA chave,
        string identificador,
        RSA? segundaChave = null,
        string? segundoIdentificador = null,
        bool incluirPrivada = false)
    {
        var chaves = new List<object> { CriarChave(chave, identificador, incluirPrivada) };
        if (segundaChave is not null)
        {
            chaves.Add(CriarChave(segundaChave, segundoIdentificador!, incluirPrivada));
        }

        var resposta = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { keys = chaves }))
        };
        resposta.Headers.CacheControl = new CacheControlHeaderValue { Public = true, MaxAge = TimeSpan.FromSeconds(60) };
        return resposta;
    }

    private static object CriarChave(RSA chave, string identificador, bool incluirPrivada)
    {
        var parametros = chave.ExportParameters(incluirPrivada);
        var jwk = new Dictionary<string, string>
        {
            ["kty"] = "RSA",
            ["use"] = "sig",
            ["alg"] = "RS256",
            ["kid"] = identificador,
            ["n"] = CodificarBase64Url(parametros.Modulus!),
            ["e"] = CodificarBase64Url(parametros.Exponent!)
        };
        if (incluirPrivada)
        {
            jwk["d"] = CodificarBase64Url(parametros.D!);
        }

        return jwk;
    }

    private static string CodificarBase64Url(byte[] valor) =>
        Convert.ToBase64String(valor)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private sealed class FabricaHttpFalsa(ManipuladorHttpFalso manipulador) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(manipulador, disposeHandler: false);
    }

    private sealed class RelogioTeste(DateTimeOffset agora) : TimeProvider
    {
        private DateTimeOffset _agora = agora;

        public override DateTimeOffset GetUtcNow() => _agora;

        public void Avançar(TimeSpan intervalo) => _agora = _agora.Add(intervalo);
    }

    private sealed class ManipuladorHttpFalso(params HttpResponseMessage[] respostas) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _respostas = new(respostas);

        public int QuantidadeChamadas { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage requisicao,
            CancellationToken tokenCancelamento)
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            QuantidadeChamadas++;
            return Task.FromResult(_respostas.Dequeue());
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var resposta in _respostas)
                {
                    resposta.Dispose();
                }
            }

            base.Dispose(disposing);
        }
    }

    private sealed class RegistroEventosFalso : IRegistroEventos
    {
        public void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem)
        {
        }

        public void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao)
        {
        }
    }
}
