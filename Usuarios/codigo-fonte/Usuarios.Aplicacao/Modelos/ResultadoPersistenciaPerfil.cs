namespace Usuarios.Aplicacao.Modelos;

public enum ResultadoPersistenciaPerfil
{
    Criado,
    RepeticaoIdempotente,
    Conflito,
    FalhaTransitoria
}
