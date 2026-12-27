using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;

namespace Identidade.Infraestrutura.Seguranca;

internal sealed class EmissorTokens : IEmissorTokens
{
    private readonly FonteChaveTokenAcesso _fonteChave;
    private readonly IConfiguration _configuracao;
    private readonly IRegistroEventos _registroEventos;
    private readonly TimeProvider _relogio;

    public EmissorTokens(
        FonteChaveTokenAcesso fonteChave,
        IConfiguration configuracao,
        IRegistroEventos registroEventos,
        TimeProvider relogio)
    {
        _fonteChave = fonteChave ?? throw new ArgumentNullException(nameof(fonteChave));
        _configuracao = configuracao ?? throw new ArgumentNullException(nameof(configuracao));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
    }

    public Task<Resultado<TokensAutenticacao>> Emitir(Guid identificadorIdentidade, CancellationToken tokenCancelamento)
    {
        try
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            if (identificadorIdentidade == Guid.Empty)
            {
                return Task.FromResult(Resultado<TokensAutenticacao>.CriarFalha(
                    new ErroAplicacao(
                        CategoriaErroAplicacao.Validacao,
                        "IdentificadorIdentidadeObrigatorio",
                        "O identificador da identidade é obrigatório.")));
            }

            var duracaoRenovacaoDias = _configuracao.GetValue<int?>("Autenticacao:TokenRenovacao:DuracaoDias") ?? 7;
            if (duracaoRenovacaoDias is < 1 or > 7)
            {
                throw new InvalidOperationException("A duração do token de renovação deve estar entre 1 e 7 dias.");
            }

            using var chave = _fonteChave.AbrirChaveAssinatura();
            var agora = _relogio.GetUtcNow();
            var expiraAcesso = agora.AddSeconds(chave.DuracaoSegundos);
            var credenciais = new SigningCredentials(
                new RsaSecurityKey(chave.Chave)
                {
                    KeyId = chave.Identificador,
                    CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
                },
                SecurityAlgorithms.RsaSha256)
            {
                CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
            };
            var declaracoes = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, identificadorIdentidade.ToString("D")),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
                new Claim(JwtRegisteredClaimNames.Iat,
                    agora.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                    ClaimValueTypes.Integer64)
            };
            var jwt = new JwtSecurityToken(
                chave.Emissor,
                chave.Audiencia,
                declaracoes,
                agora.UtcDateTime,
                expiraAcesso.UtcDateTime,
                credenciais);
            jwt.Header["kid"] = chave.Identificador;

            var tokenAcesso = new JwtSecurityTokenHandler().WriteToken(jwt);
            var tokenRenovacao = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var tokens = new TokensAutenticacao(
                tokenAcesso,
                expiraAcesso,
                tokenRenovacao,
                agora.AddDays(duracaoRenovacaoDias));

            return Task.FromResult(Resultado<TokensAutenticacao>.CriarSucesso(tokens));
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(EmissorTokens),
                nameof(Emitir),
                "Não foi possível emitir os tokens da identidade.",
                excecao);
            return Task.FromResult(Resultado<TokensAutenticacao>.CriarFalha(
                new ErroAplicacao(
                    CategoriaErroAplicacao.Interna,
                    "FalhaEmissaoTokens",
                    "Não foi possível emitir os tokens da identidade.")));
        }
    }
}
