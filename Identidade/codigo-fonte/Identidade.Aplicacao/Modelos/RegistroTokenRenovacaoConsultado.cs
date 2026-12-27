using Identidade.Dominio;

namespace Identidade.Aplicacao.Modelos;

public sealed record RegistroTokenRenovacaoConsultado(
    Guid Identificador,
    Guid IdentificadorIdentidade,
    Guid IdentificadorFamilia,
    DateTime ExpiraEmUtc,
    DateTime? RevogadoEmUtc,
    Guid? IdentificadorSubstituto,
    SituacaoCadastro SituacaoIdentidade);
