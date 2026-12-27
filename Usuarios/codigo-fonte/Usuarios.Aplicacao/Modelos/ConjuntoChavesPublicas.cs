namespace Usuarios.Aplicacao.Modelos;

public sealed record ConjuntoChavesPublicas(
    IReadOnlyList<ChavePublicaRsa> Chaves,
    DateTimeOffset ValidoAteUtc);
