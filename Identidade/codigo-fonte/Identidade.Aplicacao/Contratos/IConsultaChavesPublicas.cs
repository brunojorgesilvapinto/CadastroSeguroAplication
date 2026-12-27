using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IConsultaChavesPublicas
{
    Task<Resultado<DocumentoChavesPublicas>> Consultar(CancellationToken tokenCancelamento);
}
