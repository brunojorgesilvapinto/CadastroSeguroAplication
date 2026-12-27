using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Usuarios.Infraestrutura.Persistencia;

public sealed class FabricaContextoUsuarios : IDesignTimeDbContextFactory<ContextoUsuarios>
{
    public ContextoUsuarios CreateDbContext(string[] args)
    {
        var cadeiaConexao = Environment.GetEnvironmentVariable("ConnectionStrings__Usuarios");
        if (string.IsNullOrWhiteSpace(cadeiaConexao))
        {
            throw new InvalidOperationException(
                "Defina ConnectionStrings__Usuarios para criar ou aplicar migrations de Usuários.");
        }

        var opcoes = new DbContextOptionsBuilder<ContextoUsuarios>()
            .UseMySQL(cadeiaConexao)
            .Options;

        return new ContextoUsuarios(opcoes);
    }
}
