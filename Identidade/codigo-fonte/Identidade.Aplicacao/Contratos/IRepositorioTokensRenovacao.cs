using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IRepositorioTokensRenovacao
{
    Task<bool> CriarAtomico(
        Guid identificadorIdentidade,
        Guid identificadorFamilia,
        string tokenRenovacao,
        DateTime agoraUtc,
        DateTime expiraEmUtc,
        CancellationToken tokenCancelamento);

    Task<RegistroTokenRenovacaoConsultado?> ObterPorToken(
        string tokenRenovacao,
        CancellationToken tokenCancelamento);

    Task<ResultadoRotacaoToken> RotacionarAtomico(
        string tokenAnterior,
        string tokenNovo,
        DateTime agoraUtc,
        DateTime expiraEmUtc,
        CancellationToken tokenCancelamento);

    Task RevogarFamiliaPorToken(
        string tokenRenovacao,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento);
}
