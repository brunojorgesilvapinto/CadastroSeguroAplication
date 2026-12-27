using Identidade.Aplicacao.Contratos;
using Microsoft.Extensions.Logging;

namespace Identidade.Infraestrutura;

public sealed class RegistroEventos(ILogger<RegistroEventos> registrador) : IRegistroEventos
{
    private readonly ILogger<RegistroEventos> _registrador = registrador
        ?? throw new ArgumentNullException(nameof(registrador));

    public void RegistrarInformacao(string nomeArquivo, string nomeMetodo, string mensagem) =>
        _registrador.LogInformation("[{NomeArquivo}.{NomeMetodo}] {Mensagem}", nomeArquivo, nomeMetodo, mensagem);

    public void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem) =>
        _registrador.LogWarning("[{NomeArquivo}.{NomeMetodo}] {Mensagem}", nomeArquivo, nomeMetodo, mensagem);

    public void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao) =>
        _registrador.LogError(excecao, "[{NomeArquivo}.{NomeMetodo}] {Mensagem}", nomeArquivo, nomeMetodo, mensagem);

    public void RegistrarDepuracao(string nomeArquivo, string nomeMetodo, string mensagem) =>
        _registrador.LogDebug("[{NomeArquivo}.{NomeMetodo}] {Mensagem}", nomeArquivo, nomeMetodo, mensagem);
}
