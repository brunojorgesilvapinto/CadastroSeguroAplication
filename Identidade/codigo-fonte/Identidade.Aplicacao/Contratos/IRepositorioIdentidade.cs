using Identidade.Dominio;

namespace Identidade.Aplicacao.Contratos;

public interface IRepositorioIdentidade
{
    Task<ContaIdentidade?> ObterPorIdentificador(Guid identificador, CancellationToken tokenCancelamento);

    Task<ContaIdentidade?> ObterPorIdentificadorAcesso(string identificadorAcesso, CancellationToken tokenCancelamento);

    Task Salvar(ContaIdentidade identidade, CancellationToken tokenCancelamento);

    Task<bool> AtualizarHashSenhaSeAtual(
        Guid identificadorIdentidade,
        string hashAnterior,
        string hashNovo,
        CancellationToken tokenCancelamento);
}
