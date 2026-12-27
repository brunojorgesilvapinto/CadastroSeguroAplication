using System.Security.Cryptography;
using Testcontainers.MySql;

namespace Usuarios.Infraestrutura.Testes;

public sealed class BancoMysqlDeTeste : IAsyncLifetime
{
    private readonly MySqlContainer _contêiner;

    public BancoMysqlDeTeste()
    {
        var credencialTemporaria = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        _contêiner = new MySqlBuilder("mysql:8.4")
            .WithDatabase("usuarios_teste")
            .WithUsername($"teste_{credencialTemporaria[..12]}")
            .WithPassword(credencialTemporaria)
            .Build();
    }

    public string CadeiaConexao => _contêiner.GetConnectionString();

    public Task InitializeAsync() => _contêiner.StartAsync();

    public Task DisposeAsync() => _contêiner.DisposeAsync().AsTask();
}

[CollectionDefinition(Nome)]
public sealed class ColecaoTestesMysqlUsuarios : ICollectionFixture<BancoMysqlDeTeste>
{
    public const string Nome = "Banco MySQL da API de Usuários";
}
