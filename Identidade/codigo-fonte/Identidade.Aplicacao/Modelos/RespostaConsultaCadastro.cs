using Identidade.Dominio;

namespace Identidade.Aplicacao.Modelos;

public sealed record RespostaConsultaCadastro(
    Guid IdentificadorIdentidade,
    SituacaoCadastro Situacao);
