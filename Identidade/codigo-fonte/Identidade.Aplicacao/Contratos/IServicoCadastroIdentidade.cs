using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IServicoCadastroIdentidade
{
    Task<Resultado<RespostaCadastroIdentidade>> Cadastrar(SolicitacaoCadastroIdentidade solicitacao, CancellationToken tokenCancelamento);
}
