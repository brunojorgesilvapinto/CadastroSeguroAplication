using System.Security.Cryptography;
using Testcontainers.MySql;

namespace Usuarios.API.Testes;

public sealed class BancoMysqlApiIntegrado : IAsyncLifetime
{
    private readonly MySqlContainer _contêiner;

    public BancoMysqlApiIntegrado()
    {
        var credencialTemporaria = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        _contêiner = new MySqlBuilder("mysql:8.4")
            .WithDatabase("usuarios_api_integrado")
            .WithUsername($"teste_{credencialTemporaria[..12]}")
            .WithPassword(credencialTemporaria)
            .Build();
    }

    public string CadeiaConexao => _contêiner.GetConnectionString();

    public Task InitializeAsync() => _contêiner.StartAsync();

    public Task DisposeAsync() => _contêiner.DisposeAsync().AsTask();
}

[CollectionDefinition(Nome)]
public sealed class ColecaoTestesApiMysql : ICollectionFixture<BancoMysqlApiIntegrado>
{
    public const string Nome = "MySQL para integração HTTP da API de Usuários";
}
