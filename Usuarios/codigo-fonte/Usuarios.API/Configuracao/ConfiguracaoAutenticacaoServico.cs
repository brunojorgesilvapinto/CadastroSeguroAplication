using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Usuarios.API.Seguranca;

namespace Usuarios.API.Configuracao;

internal static class ConfiguracaoAutenticacaoServico
{
    public const string Esquema = "AutenticacaoServico";
    public const string PoliticaCriarPerfil = "CriarPerfilPorServico";
    public const string EscopoCriarPerfil = "perfis:criar";

    public static OpcoesAutenticacaoServico CarregarOpcoes(
        IConfiguration configuracao,
        IHostEnvironment ambiente) =>
        OpcoesAutenticacaoServico.Carregar(configuracao, ambiente);

    public static IServiceCollection AdicionarAutenticacaoServico(
        this IServiceCollection servicos,
        OpcoesAutenticacaoServico opcoes)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(opcoes);

        servicos.AddSingleton(opcoes);
        servicos.AddAuthentication(Esquema)
            .AddScheme<AuthenticationSchemeOptions, ManipuladorAutenticacaoServico>(Esquema, _ => { });
        servicos.AddAuthorization(autorizacao =>
            autorizacao.AddPolicy(PoliticaCriarPerfil, politica =>
                politica.RequireAuthenticatedUser()
                    .RequireAssertion(contexto =>
                        contexto.User.HasClaim("scope", EscopoCriarPerfil)
                        && contexto.User.HasClaim("sub", opcoes.ClienteIdPermitido))));

        return servicos;
    }
}
