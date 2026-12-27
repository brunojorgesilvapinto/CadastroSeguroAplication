using Usuarios.Aplicacao.Modelos;

namespace Usuarios.Aplicacao.Servicos;

public interface IServicoCriacaoPerfil
{
    Task<Resultado<ResultadoCriacaoPerfil>> CriarPerfilAsync(
        SolicitacaoCriacaoPerfil solicitacao,
        CancellationToken tokenCancelamento);
}
