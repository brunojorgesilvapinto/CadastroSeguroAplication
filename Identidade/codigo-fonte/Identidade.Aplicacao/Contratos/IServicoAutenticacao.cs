using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IServicoAutenticacao
{
    Task<Resultado<TokensAutenticacao>> Autenticar(SolicitacaoAutenticacao solicitacao, CancellationToken tokenCancelamento);
}
