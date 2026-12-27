namespace Identidade.Infraestrutura.Testes;

[CollectionDefinition(Nome, DisableParallelization = true)]
public sealed class ColecaoTestesMysql : ICollectionFixture<BancoMysqlDeTeste>
{
    public const string Nome = "TestesMySql";
}
