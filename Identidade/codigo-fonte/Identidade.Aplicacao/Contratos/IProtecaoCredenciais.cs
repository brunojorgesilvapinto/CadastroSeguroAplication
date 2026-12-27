using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IProtecaoCredenciais
{
    Task<string> GerarHashSenha(string senha, CancellationToken tokenCancelamento);

    Task<ResultadoVerificacaoSenha> VerificarSenha(
        string senha,
        string hashSenha,
        CancellationToken tokenCancelamento);
}
