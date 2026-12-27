using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IRepositorioCadastroIdentidade
{
    Task<RegistroCadastroIdempotente?> ObterPorChaveIdempotencia(
        string chaveIdempotencia,
        CancellationToken tokenCancelamento);

    Task<RegistroCadastroIdempotente?> ObterPorIdentificadorIdentidade(
        Guid identificadorIdentidade,
        CancellationToken tokenCancelamento);

    Task<bool> ExisteCadastroQueDependeDaVersaoImpressao(
        string versaoChaveImpressao,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento);

    /// <summary>
    /// Persiste a identidade, o registro de idempotência e o evento pendente na mesma transação local.
    /// Informa se persistiu, se a chave global está reservada ou se o identificador de acesso já existe.
    /// A implementação não armazena a chave em texto puro; o segredo de consulta é recebido já protegido.
    /// </summary>
    Task<ResultadoPersistenciaCadastro> TentarSalvarCadastroPendenteAtomico(
        DadosCadastroPendente cadastro,
        CancellationToken tokenCancelamento);
}
