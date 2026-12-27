using Identidade.Aplicacao.Contratos;
using Identidade.Infraestrutura.Persistencia;
using Identidade.Infraestrutura.Persistencia.Repositorios;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Identidade.Infraestrutura;

public static class RegistroDependenciasPersistencia
{
    public static IServiceCollection AdicionarPersistenciaIdentidade(
        IServiceCollection servicos,
        string conexao)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        if (string.IsNullOrWhiteSpace(conexao))
        {
            throw new ArgumentException("A conexão com o banco da Identidade é obrigatória.", nameof(conexao));
        }

        servicos.AddDbContext<ContextoIdentidade>(opcoes => opcoes.UseMySQL(conexao));
        servicos.AddScoped<RepositorioIdentidade>();
        servicos.AddScoped<IRepositorioIdentidade>(provedor => provedor.GetRequiredService<RepositorioIdentidade>());
        servicos.AddScoped<IRepositorioCadastroIdentidade>(provedor => provedor.GetRequiredService<RepositorioIdentidade>());
        return servicos;
    }
}
