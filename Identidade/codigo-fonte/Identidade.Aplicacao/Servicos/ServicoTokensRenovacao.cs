using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;

namespace Identidade.Aplicacao.Servicos;

public sealed class ServicoTokensRenovacao : IServicoTokensRenovacao
{
    private static readonly ErroAplicacao ErroTokenInvalido = new(
        CategoriaErroAplicacao.FalhaPermanente,
        "TokenRenovacaoInvalido",
        "O token de renovação não é válido.");

    private readonly IRepositorioTokensRenovacao _repositorio;
    private readonly IEmissorTokens _emissorTokens;
    private readonly IRegistroEventos _registroEventos;
    private readonly TimeProvider _relogio;

    public ServicoTokensRenovacao(
        IRepositorioTokensRenovacao repositorio,
        IEmissorTokens emissorTokens,
        IRegistroEventos registroEventos,
        TimeProvider relogio)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _emissorTokens = emissorTokens ?? throw new ArgumentNullException(nameof(emissorTokens));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
    }

    public async Task<Resultado<TokensAutenticacao>> Renovar(
        string tokenRenovacao,
        CancellationToken tokenCancelamento)
    {
        try
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(tokenRenovacao))
            {
                return Resultado<TokensAutenticacao>.CriarFalha(ErroTokenInvalido);
            }

            var registro = await _repositorio.ObterPorToken(tokenRenovacao, tokenCancelamento);
            if (registro is null)
            {
                return Resultado<TokensAutenticacao>.CriarFalha(ErroTokenInvalido);
            }

            if (registro.IdentificadorSubstituto is not null)
            {
                await _repositorio.RevogarFamiliaPorToken(
                    tokenRenovacao,
                    _relogio.GetUtcNow().UtcDateTime,
                    tokenCancelamento);
                _registroEventos.RegistrarAviso(
                    nameof(ServicoTokensRenovacao),
                    nameof(Renovar),
                    "Foi detectada a reutilização de um token de renovação já rotacionado; a família foi revogada.");
                return Resultado<TokensAutenticacao>.CriarFalha(ErroTokenInvalido);
            }

            var agora = _relogio.GetUtcNow();
            if (registro.RevogadoEmUtc is not null
                || registro.ExpiraEmUtc <= agora.UtcDateTime
                || registro.SituacaoIdentidade != SituacaoCadastro.Ativo)
            {
                return Resultado<TokensAutenticacao>.CriarFalha(ErroTokenInvalido);
            }

            var emissao = await _emissorTokens.Emitir(registro.IdentificadorIdentidade, tokenCancelamento);
            if (!emissao.Sucesso)
            {
                return Resultado<TokensAutenticacao>.CriarFalha(emissao.Erros.ToArray());
            }

            var tokens = emissao.Valor!;
            var resultadoRotacao = await _repositorio.RotacionarAtomico(
                tokenRenovacao,
                tokens.TokenRenovacao,
                agora.UtcDateTime,
                tokens.ExpiraTokenRenovacaoEm.UtcDateTime,
                tokenCancelamento);
            if (resultadoRotacao == ResultadoRotacaoToken.Rotacionado)
            {
                return Resultado<TokensAutenticacao>.CriarSucesso(tokens);
            }

            if (resultadoRotacao == ResultadoRotacaoToken.ReutilizacaoDetectada)
            {
                _registroEventos.RegistrarAviso(
                    nameof(ServicoTokensRenovacao),
                    nameof(Renovar),
                    "Foi detectada uma rotação concorrente/reutilização; a família de tokens foi revogada.");
            }

            return Resultado<TokensAutenticacao>.CriarFalha(ErroTokenInvalido);
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoTokensRenovacao),
                nameof(Renovar),
                "Não foi possível renovar a sessão.",
                excecao);
            return Resultado<TokensAutenticacao>.CriarFalha(
                new ErroAplicacao(
                    CategoriaErroAplicacao.Interna,
                    "FalhaRenovacaoTokens",
                    "Não foi possível renovar a sessão."));
        }
    }

    public async Task<Resultado<bool>> Revogar(string tokenRenovacao, CancellationToken tokenCancelamento)
    {
        try
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(tokenRenovacao))
            {
                await _repositorio.RevogarFamiliaPorToken(
                    tokenRenovacao,
                    _relogio.GetUtcNow().UtcDateTime,
                    tokenCancelamento);
            }

            return Resultado<bool>.CriarSucesso(true);
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoTokensRenovacao),
                nameof(Revogar),
                "Não foi possível revogar a sessão.",
                excecao);
            return Resultado<bool>.CriarFalha(
                new ErroAplicacao(
                    CategoriaErroAplicacao.Interna,
                    "FalhaRevogacaoTokens",
                    "Não foi possível revogar a sessão."));
        }
    }
}
