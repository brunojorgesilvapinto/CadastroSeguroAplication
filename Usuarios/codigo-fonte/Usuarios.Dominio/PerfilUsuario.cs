namespace Usuarios.Dominio;

public sealed class PerfilUsuario
{
    private PerfilUsuario()
    {
    }

    private PerfilUsuario(Guid identidadeId)
    {
        IdentidadeId = identidadeId;
    }

    public Guid IdentidadeId { get; private set; }

    public static PerfilUsuario Criar(Guid identidadeId)
    {
        if (identidadeId == Guid.Empty)
        {
            throw new ArgumentException("O identificador da identidade não pode ser vazio.", nameof(identidadeId));
        }

        return new PerfilUsuario(identidadeId);
    }
}
