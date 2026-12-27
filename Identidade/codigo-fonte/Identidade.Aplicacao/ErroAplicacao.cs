namespace Identidade.Aplicacao;

public sealed class ErroAplicacao
{
    public ErroAplicacao(
        CategoriaErroAplicacao categoria,
        string codigo,
        string mensagem,
        DateTimeOffset? tentarNovamenteEmUtc = null)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            throw new ArgumentException("O código do erro é obrigatório.", nameof(codigo));
        }

        if (string.IsNullOrWhiteSpace(mensagem))
        {
            throw new ArgumentException("A mensagem do erro é obrigatória.", nameof(mensagem));
        }

        Categoria = categoria;
        Codigo = codigo;
        Mensagem = mensagem;
        TentarNovamenteEmUtc = tentarNovamenteEmUtc?.ToUniversalTime();
    }

    public CategoriaErroAplicacao Categoria { get; }

    public string Codigo { get; }

    public string Mensagem { get; }

    public DateTimeOffset? TentarNovamenteEmUtc { get; }
}
