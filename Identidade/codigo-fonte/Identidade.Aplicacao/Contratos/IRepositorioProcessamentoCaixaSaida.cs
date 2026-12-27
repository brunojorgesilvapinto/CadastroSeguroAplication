using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;

namespace Identidade.Aplicacao.Contratos;

public interface IRepositorioProcessamentoCaixaSaida
{
    Task<IReadOnlyList<Guid>> ObterOperacoesElegiveis(
        DateTime agoraUtc,
        int limite,
        CancellationToken tokenCancelamento);

    Task<int?> TentarReivindicar(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        int duracaoConcessaoSegundos,
        CancellationToken tokenCancelamento);

    Task<SolicitacaoCriacaoPerfil?> ObterSolicitacaoReivindicada(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento);

    Task<bool> RenovarConcessao(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        int duracaoConcessaoSegundos,
        CancellationToken tokenCancelamento);

    Task<bool> AgendarNovaTentativa(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        DateTime proximaTentativaEmUtc,
        CancellationToken tokenCancelamento);

    Task<bool> ConcluirAtomico(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento);

    Task<bool> EncaminharParaRevisaoAtomico(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento);

    Task<SituacaoCadastro?> ObterSituacaoPorOperacao(
        Guid identificadorOperacao,
        CancellationToken tokenCancelamento);

    Task<int> RemoverSegredosConsultaExpirados(
        DateTime limiteUtc,
        int limite,
        CancellationToken tokenCancelamento);
}
