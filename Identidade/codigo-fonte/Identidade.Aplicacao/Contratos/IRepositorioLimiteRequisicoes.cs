namespace Identidade.Aplicacao.Contratos;

public interface IRepositorioLimiteRequisicoes
{
    Task<DateTimeOffset?> TentarConsumir(
        string identificadorParticao,
        DateTime inicioJanelaUtc,
        DateTime fimJanelaUtc,
        int limite,
        CancellationToken tokenCancelamento);
}
