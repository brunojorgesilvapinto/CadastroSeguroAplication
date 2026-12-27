using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Aplicacao.Servicos;
using Microsoft.Extensions.Configuration;

namespace Identidade.API.Configuracao;

public static class RegistroDependenciasAplicacao
{
    public static IServiceCollection AdicionarServicosAplicacao(
        this IServiceCollection servicos,
        IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(configuracao);

        var opcoesCaixaSaida = configuracao.GetSection("CaixaSaida").Get<OpcoesCaixaSaida>() ?? new OpcoesCaixaSaida();
        opcoesCaixaSaida.Validar();
        var opcoesLimites = configuracao.GetSection("LimitesRequisicoes").Get<OpcoesLimitesRequisicoes>()
            ?? new OpcoesLimitesRequisicoes();
        opcoesLimites.Validar();

        servicos.AddScoped<IServicoCadastroIdentidade, ServicoCadastroIdentidade>();
        servicos.AddScoped<IServicoConsultaCadastro, ServicoConsultaCadastro>();
        servicos.AddScoped<IServicoAutenticacao, ServicoAutenticacao>();
        servicos.AddScoped<IServicoTokensRenovacao, ServicoTokensRenovacao>();
        servicos.AddScoped<ServicoElegibilidadeAutenticacao>();
        servicos.AddScoped<IServicoProcessamentoCaixaSaida, ServicoProcessamentoCaixaSaida>();
        servicos.AddSingleton(opcoesCaixaSaida);
        servicos.AddSingleton(opcoesLimites);
        servicos.AddSingleton<TimeProvider>(TimeProvider.System);
        servicos.AddSingleton<Random>(Random.Shared);

        return servicos;
    }
}
