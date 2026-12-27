using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IServicoConsultaCadastro
{
    Task<Resultado<RespostaConsultaCadastro>> Consultar(SolicitacaoConsultaCadastro solicitacao, CancellationToken tokenCancelamento);
}
