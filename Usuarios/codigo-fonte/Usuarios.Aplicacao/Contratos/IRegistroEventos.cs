namespace Usuarios.Aplicacao.Contratos;

public interface IRegistroEventos
{
    void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem);

    void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao);
}
