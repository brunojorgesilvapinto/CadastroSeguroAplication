using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Usuarios.API.Configuracao;
using Usuarios.Aplicacao.Contratos;

namespace Usuarios.API.Seguranca;

internal sealed class ManipuladorAutenticacaoServico : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private const string MensagemFalhaChavePublica = "Não foi possível validar a assinatura do token neste momento.";
    private readonly IConsultaChavesPublicas _consultaChavesPublicas;
    private readonly OpcoesAutenticacaoServico _opcoes;
    private bool _jwksIndisponivel;
    private int _retryAfterSegundos;

    public ManipuladorAutenticacaoServico(
        IOptionsMonitor<AuthenticationSchemeOptions> opcoesEsquema,
        ILoggerFactory fabricaRegistros,
        System.Text.Encodings.Web.UrlEncoder codificadorUrl,
        IConsultaChavesPublicas consultaChavesPublicas,
        OpcoesAutenticacaoServico opcoes)
        : base(opcoesEsquema, fabricaRegistros, codificadorUrl)
    {
        _consultaChavesPublicas = consultaChavesPublicas
            ?? throw new ArgumentNullException(nameof(consultaChavesPublicas));
        _opcoes = opcoes ?? throw new ArgumentNullException(nameof(opcoes));
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var valoresAutorizacao = Request.Headers.Authorization;
        if (valoresAutorizacao.Count == 0)
        {
            return AuthenticateResult.NoResult();
        }

        if (valoresAutorizacao.Count != 1
            || !AuthenticationHeaderValue.TryParse(valoresAutorizacao[0], out var autorizacao)
            || !string.Equals(autorizacao.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(autorizacao.Parameter))
        {
            return NegarToken("O header Authorization não contém um token Bearer válido.");
        }

        var leitorJwt = new JwtSecurityTokenHandler { MapInboundClaims = false };
        if (!leitorJwt.CanReadToken(autorizacao.Parameter))
        {
            return NegarToken("O token Bearer não tem formato JWT válido.");
        }

        JwtSecurityToken token;
        try
        {
            token = leitorJwt.ReadJwtToken(autorizacao.Parameter);
        }
        catch (ArgumentException)
        {
            return NegarToken("O token Bearer não tem formato JWT válido.");
        }

        if (!string.Equals(token.Header.Alg, SecurityAlgorithms.RsaSha256, StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(token.Header.Kid))
        {
            return NegarToken("O token Bearer não usa RS256 ou não contém kid.");
        }

        if (token.Claims.Count(declaracao => declaracao.Type == JwtRegisteredClaimNames.Sub) != 1
            || token.Claims.Count(declaracao => declaracao.Type == "scope") != 1)
        {
            return NegarToken("O token Bearer não contém claims de serviço únicas.");
        }

        if (!TokenTemVidaValida(token))
        {
            return NegarToken("O intervalo iat/exp do token Bearer não é permitido.");
        }

        var documentoChaves = await _consultaChavesPublicas.ConsultarAsync(
            forcarAtualizacao: false,
            Context.RequestAborted);
        if (!documentoChaves.Sucesso || documentoChaves.Valor is null)
        {
            MarcarJwksIndisponivel(documentoChaves.Erros.FirstOrDefault()?.TentarNovamenteEmUtc);
            return AuthenticateResult.Fail(MensagemFalhaChavePublica);
        }

        var chave = documentoChaves.Valor.Chaves.SingleOrDefault(
            elemento => string.Equals(elemento.IdentificadorChave, token.Header.Kid, StringComparison.Ordinal));
        if (chave is null)
        {
            documentoChaves = await _consultaChavesPublicas.ConsultarAsync(
                forcarAtualizacao: true,
                Context.RequestAborted);
            if (!documentoChaves.Sucesso || documentoChaves.Valor is null)
            {
                MarcarJwksIndisponivel(documentoChaves.Erros.FirstOrDefault()?.TentarNovamenteEmUtc);
                return AuthenticateResult.Fail(MensagemFalhaChavePublica);
            }

            chave = documentoChaves.Valor.Chaves.SingleOrDefault(
                elemento => string.Equals(elemento.IdentificadorChave, token.Header.Kid, StringComparison.Ordinal));
            if (chave is null)
            {
                return AuthenticateResult.Fail("O kid do token não está publicado no JWKS válido.");
            }
        }

        try
        {
            using var chaveRsa = RSA.Create();
            chaveRsa.ImportParameters(new RSAParameters
            {
                Modulus = DecodificarBase64Url(chave.ModuloBase64Url),
                Exponent = DecodificarBase64Url(chave.ExpoenteBase64Url)
            });

            var fabricaCriptografia = new CryptoProviderFactory { CacheSignatureProviders = false };

            var parametrosValidacao = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = _opcoes.EmissorEsperado,
                ValidateAudience = true,
                ValidAudience = _opcoes.AudienciaEsperada,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ClockSkew = TimeSpan.FromSeconds(_opcoes.ToleranciaRelogioSegundos),
                IssuerSigningKey = new RsaSecurityKey(chaveRsa)
                {
                    KeyId = token.Header.Kid,
                    CryptoProviderFactory = fabricaCriptografia
                },
                CryptoProviderFactory = fabricaCriptografia
            };

            var principal = leitorJwt.ValidateToken(autorizacao.Parameter, parametrosValidacao, out _);
            return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
        }
        catch (SecurityTokenException excecao)
        {
            Logger.LogWarning(
                "[ManipuladorAutenticacaoServico.HandleAuthenticateAsync] O token falhou na validação de assinatura, emissor, audiência ou tempo ({TipoFalha}).",
                excecao.GetType().Name);
            return NegarToken("O token Bearer não passou pela validação criptográfica ou de claims.");
        }
        catch (CryptographicException excecao)
        {
            Logger.LogWarning(
                "[ManipuladorAutenticacaoServico.HandleAuthenticateAsync] A chave pública não validou a assinatura do token ({TipoFalha}).",
                excecao.GetType().Name);
            return NegarToken("A chave pública JWKS não pode validar o token Bearer.");
        }
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties propriedades)
    {
        if (!_jwksIndisponivel)
        {
            await base.HandleChallengeAsync(propriedades);
            return;
        }

        Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        Response.Headers.RetryAfter = _retryAfterSegundos.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Response.ContentType = "application/problem+json";
        await Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "Autenticação temporariamente indisponível",
                Detail = MensagemFalhaChavePublica,
                Instance = Request.Path
            },
            cancellationToken: Context.RequestAborted);
    }

    private void MarcarJwksIndisponivel(DateTimeOffset? tentarNovamenteEmUtc)
    {
        _jwksIndisponivel = true;
        var segundosRestantes = tentarNovamenteEmUtc is { } instante
            ? (int)Math.Ceiling((instante - DateTimeOffset.UtcNow).TotalSeconds)
            : _opcoes.RetryAfterSegundos;
        _retryAfterSegundos = Math.Clamp(segundosRestantes, 1, 60);
    }

    private AuthenticateResult NegarToken(string motivo)
    {
        Logger.LogWarning(
            "[ManipuladorAutenticacaoServico.HandleAuthenticateAsync] {Motivo}",
            motivo);
        return AuthenticateResult.Fail(motivo);
    }

    private bool TokenTemVidaValida(JwtSecurityToken token)
    {
        var declaracoesEmissao = token.Claims
            .Where(declaracao => declaracao.Type == JwtRegisteredClaimNames.Iat)
            .ToArray();
        if (declaracoesEmissao.Length != 1)
        {
            return false;
        }

        var valorEmissao = declaracoesEmissao[0].Value;
        if (!long.TryParse(
                valorEmissao,
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out var segundosEmissao))
        {
            return false;
        }

        DateTimeOffset emissao;
        try
        {
            emissao = DateTimeOffset.FromUnixTimeSeconds(segundosEmissao);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        var expiracao = new DateTimeOffset(DateTime.SpecifyKind(token.ValidTo, DateTimeKind.Utc));
        var duracao = expiracao - emissao;
        return duracao > TimeSpan.Zero
            && duracao <= TimeSpan.FromSeconds(300)
            && emissao <= DateTimeOffset.UtcNow.AddSeconds(_opcoes.ToleranciaRelogioSegundos);
    }

    private static byte[] DecodificarBase64Url(string valor)
    {
        var base64 = valor.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - base64.Length % 4) % 4), '=');
        return Convert.FromBase64String(base64);
    }
}
