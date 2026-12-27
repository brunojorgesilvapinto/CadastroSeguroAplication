namespace Identidade.Aplicacao.Contratos;

/// <summary>
/// Abstrai o registro de eventos e exige a composição da origem como [NomeArquivo.NomeMetodo].
/// </summary>
public interface IRegistroEventos
{
    void RegistrarInformacao(string nomeArquivo, string nomeMetodo, string mensagem);

    void RegistrarAviso(string nomeArquivo, string nomeMetodo, string mensagem);

    void RegistrarErro(string nomeArquivo, string nomeMetodo, string mensagem, Exception excecao);

    void RegistrarDepuracao(string nomeArquivo, string nomeMetodo, string mensagem);
}
