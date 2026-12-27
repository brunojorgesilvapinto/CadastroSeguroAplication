namespace Identidade.API;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class LimitarRequisicoesAttribute(string nome) : Attribute
{
    public string Nome { get; } = string.IsNullOrWhiteSpace(nome)
        ? throw new ArgumentException("O nome da política é obrigatório.", nameof(nome))
        : nome;
}
