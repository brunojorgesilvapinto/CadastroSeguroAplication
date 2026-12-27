using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IServicoTokensRenovacao
{
    Task<Resultado<TokensAutenticacao>> Renovar(string tokenRenovacao, CancellationToken tokenCancelamento);

    Task<Resultado<bool>> Revogar(string tokenRenovacao, CancellationToken tokenCancelamento);
}
