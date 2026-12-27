using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IImpressaoDigitalCadastro
{
    string VersaoChaveAtiva { get; }

    Task<string> Gerar(SolicitacaoCadastroIdentidade solicitacao, CancellationToken tokenCancelamento);

    Task<string> Gerar(
        SolicitacaoCadastroIdentidade solicitacao,
        string versaoChave,
        CancellationToken tokenCancelamento);
}
