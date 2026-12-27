namespace Identidade.Aplicacao.Modelos;

/// <summary>
/// Identifica a identidade e a operação idempotente solicitadas à API de Usuários.
/// Os campos de perfil serão definidos junto ao contrato HTTP dessa API.
/// </summary>
public sealed record SolicitacaoCriacaoPerfil(
    Guid IdentificadorIdentidade,
    Guid IdentificadorOperacao);
