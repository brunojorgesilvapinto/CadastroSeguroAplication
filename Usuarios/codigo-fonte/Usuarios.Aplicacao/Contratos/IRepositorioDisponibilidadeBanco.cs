namespace Usuarios.Aplicacao.Contratos;

public interface IRepositorioDisponibilidadeBanco
{
    Task<bool> BancoEEsquemaDisponiveisAsync(CancellationToken tokenCancelamento);
}
