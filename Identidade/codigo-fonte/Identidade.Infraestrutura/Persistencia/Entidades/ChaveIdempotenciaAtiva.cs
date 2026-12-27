namespace Identidade.Infraestrutura.Persistencia.Entidades;

public sealed class ChaveIdempotenciaAtiva
{
    private ChaveIdempotenciaAtiva()
    {
    }

    public ChaveIdempotenciaAtiva(string hashChave, Guid identificadorRegistro)
    {
        HashChave = hashChave;
        IdentificadorRegistro = identificadorRegistro;
    }

    public string HashChave { get; private set; } = string.Empty;

    public Guid IdentificadorRegistro { get; private set; }

    public RegistroIdempotenciaCadastro Registro { get; private set; } = null!;
}
