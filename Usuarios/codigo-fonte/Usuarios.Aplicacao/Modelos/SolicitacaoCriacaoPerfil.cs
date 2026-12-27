namespace Usuarios.Aplicacao.Modelos;

public sealed record SolicitacaoCriacaoPerfil(
    Guid IdentidadeId,
    string? ChaveIdempotencia);
