using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;

namespace Identidade.Aplicacao.Contratos;

public interface IServicoProcessamentoCaixaSaida
{
    Task<Resultado<SituacaoCadastro>> ProcessarOperacaoSincrona(
        Guid identificadorOperacao,
        CancellationToken tokenCancelamento);

    Task<Resultado<int>> ProcessarPendentes(CancellationToken tokenCancelamento);
}
