using System.Security.Claims;
using System.Globalization;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;

namespace Identidade.Infraestrutura.Seguranca;

internal sealed class EmissorTokenServico(FonteChavesJwt fonteChaves)
{
    private readonly FonteChavesJwt _fonteChaves = fonteChaves
        ?? throw new ArgumentNullException(nameof(fonteChaves));

    public string Emitir()
    {
        using var chave = _fonteChaves.AbrirChaveAssinatura();
        var agora = DateTime.UtcNow;
        var fabricaCriptografia = new CryptoProviderFactory { CacheSignatureProviders = false };
        var chaveSegura = new RsaSecurityKey(chave.Chave)
        {
            KeyId = chave.Identificador,
            CryptoProviderFactory = fabricaCriptografia
        };
        var credenciais = new SigningCredentials(chaveSegura, SecurityAlgorithms.RsaSha256)
        {
            CryptoProviderFactory = fabricaCriptografia
        };
        var declaracoes = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, chave.ClienteId),
            new Claim("scope", "perfis:criar"),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new Claim(JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(agora).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer64)
        };
        var token = new JwtSecurityToken(
            chave.Emissor,
            chave.Audiencia,
            declaracoes,
            agora,
            agora.AddSeconds(chave.DuracaoSegundos),
            credenciais);
        token.Header["kid"] = chave.Identificador;

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
