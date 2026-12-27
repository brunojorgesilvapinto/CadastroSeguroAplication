namespace Usuarios.Infraestrutura.Persistencia.Entidades;

internal sealed class OperacaoIdempotencia
{
    private OperacaoIdempotencia()
    {
    }

    public OperacaoIdempotencia(Guid identificadorOperacao, Guid identidadeId)
    {
        IdentificadorOperacao = identificadorOperacao;
        IdentidadeId = identidadeId;
    }

    public Guid IdentificadorOperacao { get; private set; }

    public Guid IdentidadeId { get; private set; }
}
