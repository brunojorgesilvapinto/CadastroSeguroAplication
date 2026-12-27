using Identidade.Dominio;

namespace Identidade.Aplicacao.Modelos;

public sealed record DadosCadastroPendente(
    ContaIdentidade Identidade,
    string ChaveIdempotencia,
    string ImpressaoDigitalSolicitacao,
    string VersaoChaveImpressao,
    string VerificadorSegredoConsulta,
    string SegredoConsultaProtegido,
    SolicitacaoCriacaoPerfil EventoCriacaoPerfil,
    DateTime CriadoEmUtc,
    DateTime ExpiraEmUtc);
