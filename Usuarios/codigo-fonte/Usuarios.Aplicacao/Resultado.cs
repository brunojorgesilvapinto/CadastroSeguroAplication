namespace Usuarios.Aplicacao;

public sealed class Resultado<T>
{
    private Resultado(bool sucesso, T? valor, IReadOnlyList<ErroAplicacao> erros)
    {
        Sucesso = sucesso;
        Valor = valor;
        Erros = erros;
    }

    public bool Sucesso { get; }

    public T? Valor { get; }

    public IReadOnlyList<ErroAplicacao> Erros { get; }

    public static Resultado<T> CriarSucesso(T valor) =>
        new(true, valor, Array.Empty<ErroAplicacao>());

    public static Resultado<T> CriarFalha(params ErroAplicacao[] erros)
    {
        ArgumentNullException.ThrowIfNull(erros);
        if (erros.Length == 0)
        {
            throw new ArgumentException("Uma falha precisa conter pelo menos um erro.", nameof(erros));
        }

        return new(false, default, Array.AsReadOnly(erros));
    }
}
