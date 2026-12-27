using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Usuarios.Aplicacao.Contratos;
using Usuarios.Infraestrutura.Persistencia;
using Usuarios.Infraestrutura.Persistencia.Repositorios;
using Usuarios.Infraestrutura.Seguranca;

namespace Usuarios.Infraestrutura;

public static class RegistroDependenciasInfraestrutura
{
    public static IServiceCollection AdicionarInfraestruturaUsuarios(
        this IServiceCollection servicos,
        string cadeiaConexao,
        OpcoesConsultaChavesPublicas opcoesChavesPublicas)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentException.ThrowIfNullOrWhiteSpace(cadeiaConexao);
        ArgumentNullException.ThrowIfNull(opcoesChavesPublicas);

        servicos.AddDbContext<ContextoUsuarios>(opcoes => opcoes.UseMySQL(cadeiaConexao));
        servicos.AddScoped<RepositorioPerfis>();
        servicos.AddScoped<IRepositorioPerfis>(provedor => provedor.GetRequiredService<RepositorioPerfis>());
        servicos.AddScoped<IRepositorioDisponibilidadeBanco>(provedor => provedor.GetRequiredService<RepositorioPerfis>());
        servicos.AddSingleton<IRegistroEventos, RegistroEventos>();
        servicos.AddSingleton(opcoesChavesPublicas);
        servicos.AddSingleton(TimeProvider.System);
        servicos.AddHttpClient(ServicoConsultaChavesPublicas.NomeClienteHttp, cliente =>
            cliente.Timeout = TimeSpan.FromSeconds(opcoesChavesPublicas.TempoLimiteSegundos))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false
            });
        servicos.AddSingleton<IConsultaChavesPublicas, ServicoConsultaChavesPublicas>();

        return servicos;
    }
}
