using Identidade.Dominio;

namespace Identidade.Aplicacao.Modelos;

public sealed record RespostaCadastroIdentidade(
    Guid IdentificadorIdentidade,
    SituacaoCadastro Situacao,
    string SegredoConsulta);
