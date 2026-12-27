namespace Identidade.Aplicacao.Contratos;

public interface IRepositorioDisponibilidadeBanco
{
    Task<bool> BancoEEsquemaDisponiveis(CancellationToken tokenCancelamento);
}
