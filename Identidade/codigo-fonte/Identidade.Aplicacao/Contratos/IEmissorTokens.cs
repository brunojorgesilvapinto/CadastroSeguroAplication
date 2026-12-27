using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IEmissorTokens
{
    Task<Resultado<TokensAutenticacao>> Emitir(Guid identificadorIdentidade, CancellationToken tokenCancelamento);
}
