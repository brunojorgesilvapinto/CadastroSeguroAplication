using Identidade.Dominio;

namespace Identidade.Aplicacao.Modelos;

public sealed record RegistroCadastroIdempotente(
    Guid IdentificadorIdentidade,
    SituacaoCadastro Situacao,
    string ImpressaoDigitalSolicitacao,
    string VersaoChaveImpressao,
    string VerificadorSegredoConsulta,
    string? SegredoConsultaProtegido,
    DateTime CriadoEmUtc,
    DateTime ExpiraEmUtc);
