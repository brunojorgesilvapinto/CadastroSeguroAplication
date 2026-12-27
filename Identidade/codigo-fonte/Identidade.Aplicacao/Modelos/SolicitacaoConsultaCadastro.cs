namespace Identidade.Aplicacao.Modelos;

public sealed record SolicitacaoConsultaCadastro(
    Guid IdentificadorIdentidade,
    string SegredoConsulta);
