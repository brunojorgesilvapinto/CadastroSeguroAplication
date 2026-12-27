using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IIntegracaoHttpUsuarios
{
    Task<Resultado<bool>> CriarPerfil(SolicitacaoCriacaoPerfil solicitacao, CancellationToken tokenCancelamento);
}
