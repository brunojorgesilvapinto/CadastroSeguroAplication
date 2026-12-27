using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Identidade.API.Configuracao;

public static class ConfiguracaoAutenticacaoJwt
{
    public static IServiceCollection AdicionarAutenticacaoTokenAcesso(
        this IServiceCollection servicos,
        IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        servicos.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(opcoes =>
            {
                opcoes.MapInboundClaims = false;
                opcoes.IncludeErrorDetails = false;
                opcoes.SaveToken = false;
                opcoes.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = configuracao["Autenticacao:TokenAcesso:Emissor"] ?? "Identidade",
                    IssuerValidator = (emissor, _, parametros) =>
                    {
                        if (string.Equals(emissor, parametros.ValidIssuer, StringComparison.Ordinal))
                        {
                            return emissor;
                        }

                        throw new SecurityTokenInvalidIssuerException("O emissor do token não é válido.");
                    },
                    ValidateAudience = true,
                    ValidAudience = configuracao["Autenticacao:TokenAcesso:Audiencia"] ?? "AplicacaoCadastro",
                    AudienceValidator = (audiencias, _, parametros) =>
                        audiencias is not null
                        && audiencias.Contains(parametros.ValidAudience!, StringComparer.Ordinal),
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ValidateIssuerSigningKey = true,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ClockSkew = TimeSpan.FromSeconds(60),
                    IssuerSigningKeyResolver = (_, _, identificadorChave, _) =>
                        ObterChavesPublicas(configuracao, identificadorChave)
                };
            });

        return servicos;
    }

    private static IReadOnlyList<SecurityKey> ObterChavesPublicas(
        IConfiguration configuracao,
        string? identificadorChave)
    {
        if (string.IsNullOrWhiteSpace(identificadorChave))
        {
            return Array.Empty<SecurityKey>();
        }

        var chaves = new List<SecurityKey>();
        var identificadorAtual = configuracao["Autenticacao:TokenAcesso:ChavePrivada:Kid"];
        var caminhoAtual = configuracao["Autenticacao:TokenAcesso:ChavePrivada:CaminhoArquivo"];
        if (string.Equals(identificadorChave, identificadorAtual, StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(caminhoAtual))
        {
            using var chaveAtual = RSA.Create();
            chaveAtual.ImportFromPem(File.ReadAllText(caminhoAtual));
            chaves.Add(CriarChavePublica(chaveAtual, identificadorChave));
        }

        foreach (var chaveAnterior in configuracao
                     .GetSection("Autenticacao:TokenAcesso:ChavesPublicasAnteriores")
                     .GetChildren())
        {
            if (!string.Equals(chaveAnterior["Kid"], identificadorChave, StringComparison.Ordinal))
            {
                continue;
            }

            var caminho = chaveAnterior["CaminhoArquivo"];
            if (string.IsNullOrWhiteSpace(caminho))
            {
                return Array.Empty<SecurityKey>();
            }

            var pem = File.ReadAllText(caminho);
            if (pem.Contains("PRIVATE KEY", StringComparison.Ordinal))
            {
                return Array.Empty<SecurityKey>();
            }

            using var chaveAnteriorPublica = RSA.Create();
            chaveAnteriorPublica.ImportFromPem(pem);
            chaves.Add(CriarChavePublica(chaveAnteriorPublica, identificadorChave));
        }

        return chaves.AsReadOnly();
    }

    private static SecurityKey CriarChavePublica(RSA chave, string identificadorChave)
    {
        if (chave.KeySize < 2048)
        {
            throw new InvalidOperationException("A chave pública RSA deve ter pelo menos 2048 bits.");
        }

        return new RsaSecurityKey(chave.ExportParameters(includePrivateParameters: false))
        {
            KeyId = identificadorChave
        };
    }
}
