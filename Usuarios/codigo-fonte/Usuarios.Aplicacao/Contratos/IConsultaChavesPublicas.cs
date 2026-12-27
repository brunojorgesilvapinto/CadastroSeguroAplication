using Usuarios.Aplicacao.Modelos;

namespace Usuarios.Aplicacao.Contratos;

public interface IConsultaChavesPublicas
{
    Task<Resultado<ConjuntoChavesPublicas>> ConsultarAsync(
        bool forcarAtualizacao,
        CancellationToken tokenCancelamento);
}
