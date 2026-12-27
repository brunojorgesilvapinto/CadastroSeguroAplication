using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Identidade.Infraestrutura.Persistencia;

public sealed class FabricaContextoIdentidade : IDesignTimeDbContextFactory<ContextoIdentidade>
{
    public ContextoIdentidade CreateDbContext(string[] args)
    {
        var conexao = Environment.GetEnvironmentVariable("ConnectionStrings__Identidade");
        if (string.IsNullOrWhiteSpace(conexao))
        {
            throw new InvalidOperationException(
                "Defina a variável ConnectionStrings__Identidade para criar ou aplicar migrações.");
        }

        var opcoes = new DbContextOptionsBuilder<ContextoIdentidade>()
            .UseMySQL(conexao)
            .Options;

        return new ContextoIdentidade(opcoes);
    }
}
