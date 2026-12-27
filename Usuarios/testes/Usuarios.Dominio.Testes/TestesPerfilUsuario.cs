using Usuarios.Dominio;

namespace Usuarios.Dominio.Testes;

public sealed class TestesPerfilUsuario
{
    [Fact]
    public void CriarComIdentidadeValidaMantemIdentificador()
    {
        var identidadeId = Guid.NewGuid();

        var perfil = PerfilUsuario.Criar(identidadeId);

        Assert.Equal(identidadeId, perfil.IdentidadeId);
    }

    [Fact]
    public void CriarComIdentidadeVaziaRejeitaEntrada()
    {
        var excecao = Assert.Throws<ArgumentException>(() => PerfilUsuario.Criar(Guid.Empty));

        Assert.Equal("identidadeId", excecao.ParamName);
    }
}
