using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Microsoft.AspNetCore.Identity;

namespace Identidade.Infraestrutura.Seguranca;

public sealed class ProtecaoCredenciais(IPasswordHasher<object> codificador) : IProtecaoCredenciais
{
    private readonly IPasswordHasher<object> _codificador = codificador
        ?? throw new ArgumentNullException(nameof(codificador));

    public Task<string> GerarHashSenha(string senha, CancellationToken tokenCancelamento)
    {
        tokenCancelamento.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(senha);

        return Task.FromResult(_codificador.HashPassword(new object(), senha));
    }

    public Task<ResultadoVerificacaoSenha> VerificarSenha(
        string senha,
        string hashSenha,
        CancellationToken tokenCancelamento)
    {
        tokenCancelamento.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(senha) || string.IsNullOrEmpty(hashSenha))
        {
            return Task.FromResult(new ResultadoVerificacaoSenha(false, false));
        }

        var resultado = _codificador.VerifyHashedPassword(new object(), hashSenha, senha);
        return Task.FromResult(new ResultadoVerificacaoSenha(
            resultado != PasswordVerificationResult.Failed,
            resultado == PasswordVerificationResult.SuccessRehashNeeded));
    }
}
