namespace Usuarios.Aplicacao;

public sealed record ErroAplicacao(
    CategoriaErroAplicacao Categoria,
    string Codigo,
    string Mensagem,
    DateTimeOffset? TentarNovamenteEmUtc = null);
