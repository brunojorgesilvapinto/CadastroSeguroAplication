using Microsoft.Extensions.Logging;
using Usuarios.Aplicacao.Contratos;

namespace Usuarios.Infraestrutura;

internal sealed class RegistroEventos(ILogger<RegistroEventos> registro) : IRegistroEventos
{
    private readonly ILogger<RegistroEventos> _registro = registro
        ?? throw new ArgumentNullException(nameof(registro));

    public void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem) =>
        _registro.LogWarning("[{NomeArquivo}.{NomeMetodo}] {Mensagem}", nomeArquivo, nomeMetodo, mensagem);

    public void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao) =>
        _registro.LogError(excecao, "[{NomeArquivo}.{NomeMetodo}] {Mensagem}", nomeArquivo, nomeMetodo, mensagem);
}
