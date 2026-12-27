namespace Identidade.Aplicacao;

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

    public static Resultado<T> CriarSucesso(T valor)
    {
        if (valor is null)
        {
            throw new ArgumentNullException(nameof(valor), "O valor de sucesso é obrigatório.");
        }

        return new Resultado<T>(true, valor, Array.Empty<ErroAplicacao>());
    }

    public static Resultado<T> CriarFalha(params ErroAplicacao[] erros)
    {
        if (erros is null || erros.Length == 0)
        {
            throw new ArgumentException("Uma falha deve conter ao menos um erro.", nameof(erros));
        }

        var errosCopiados = erros.ToArray();
        if (errosCopiados.Any(erro => erro is null))
        {
            throw new ArgumentException("A lista de erros não pode conter valores nulos.", nameof(erros));
        }

        return new Resultado<T>(false, default, Array.AsReadOnly(errosCopiados));
    }
}
