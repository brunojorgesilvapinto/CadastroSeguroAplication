using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;

namespace Identidade.Aplicacao.Servicos;

public sealed class ServicoAutenticacao : IServicoAutenticacao
{
    private static readonly ErroAplicacao ErroCredenciaisInvalidas = new(
        CategoriaErroAplicacao.FalhaPermanente,
        "CredenciaisInvalidas",
        "As credenciais informadas não são válidas.");
    private static readonly ErroAplicacao ErroFalhaInterna = new(
        CategoriaErroAplicacao.Interna,
        "FalhaAutenticacao",
        "Não foi possível concluir a autenticação.");

    private readonly IRepositorioIdentidade _repositorioIdentidade;
    private readonly IProtecaoCredenciais _protecaoCredenciais;
    private readonly ServicoElegibilidadeAutenticacao _servicoElegibilidade;
    private readonly IEmissorTokens _emissorTokens;
    private readonly IRepositorioTokensRenovacao _repositorioTokens;
    private readonly IRegistroEventos _registroEventos;
    private readonly TimeProvider _relogio;

    public ServicoAutenticacao(
        IRepositorioIdentidade repositorioIdentidade,
        IProtecaoCredenciais protecaoCredenciais,
        ServicoElegibilidadeAutenticacao servicoElegibilidade,
        IEmissorTokens emissorTokens,
        IRepositorioTokensRenovacao repositorioTokens,
        IRegistroEventos registroEventos,
        TimeProvider relogio)
    {
        _repositorioIdentidade = repositorioIdentidade ?? throw new ArgumentNullException(nameof(repositorioIdentidade));
        _protecaoCredenciais = protecaoCredenciais ?? throw new ArgumentNullException(nameof(protecaoCredenciais));
        _servicoElegibilidade = servicoElegibilidade ?? throw new ArgumentNullException(nameof(servicoElegibilidade));
        _emissorTokens = emissorTokens ?? throw new ArgumentNullException(nameof(emissorTokens));
        _repositorioTokens = repositorioTokens ?? throw new ArgumentNullException(nameof(repositorioTokens));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
    }

    public async Task<Resultado<TokensAutenticacao>> Autenticar(
        SolicitacaoAutenticacao solicitacao,
        CancellationToken tokenCancelamento)
    {
        try
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            if (solicitacao is null
                || string.IsNullOrWhiteSpace(solicitacao.IdentificadorAcesso)
                || string.IsNullOrWhiteSpace(solicitacao.Senha))
            {
                return Resultado<TokensAutenticacao>.CriarFalha(ErroCredenciaisInvalidas);
            }

            var identidade = await _repositorioIdentidade.ObterPorIdentificadorAcesso(
                ContaIdentidade.NormalizarIdentificadorAcesso(solicitacao.IdentificadorAcesso),
                tokenCancelamento);
            if (identidade is null)
            {
                return Resultado<TokensAutenticacao>.CriarFalha(ErroCredenciaisInvalidas);
            }

            var verificacaoSenha = await _protecaoCredenciais.VerificarSenha(
                solicitacao.Senha,
                identidade.HashSenha,
                tokenCancelamento);
            if (!verificacaoSenha.SenhaValida)
            {
                return Resultado<TokensAutenticacao>.CriarFalha(ErroCredenciaisInvalidas);
            }

            var elegibilidade = await _servicoElegibilidade.VerificarPodeAutenticar(
                identidade.Identificador,
                tokenCancelamento);
            if (!elegibilidade.Sucesso)
            {
                return elegibilidade.Erros.Any(erro => erro.Categoria == CategoriaErroAplicacao.Interna)
                    ? Resultado<TokensAutenticacao>.CriarFalha(ErroFalhaInterna)
                    : Resultado<TokensAutenticacao>.CriarFalha(ErroCredenciaisInvalidas);
            }

            if (verificacaoSenha.RehashNecessario)
            {
                var hashAtualizado = await _protecaoCredenciais.GerarHashSenha(
                    solicitacao.Senha,
                    tokenCancelamento);
                var atualizado = await _repositorioIdentidade.AtualizarHashSenhaSeAtual(
                    identidade.Identificador,
                    identidade.HashSenha,
                    hashAtualizado,
                    tokenCancelamento);

                if (!atualizado)
                {
                    var identidadeAtual = await _repositorioIdentidade.ObterPorIdentificador(
                        identidade.Identificador,
                        tokenCancelamento);
                    if (identidadeAtual is null
                        || !(await _protecaoCredenciais.VerificarSenha(
                            solicitacao.Senha,
                            identidadeAtual.HashSenha,
                            tokenCancelamento)).SenhaValida)
                    {
                        return Resultado<TokensAutenticacao>.CriarFalha(ErroCredenciaisInvalidas);
                    }
                }
            }

            var resultadoEmissao = await _emissorTokens.Emitir(identidade.Identificador, tokenCancelamento);
            if (!resultadoEmissao.Sucesso)
            {
                return Resultado<TokensAutenticacao>.CriarFalha(resultadoEmissao.Erros.ToArray());
            }

            var tokens = resultadoEmissao.Valor!;
            var agora = _relogio.GetUtcNow();
            var persistido = await _repositorioTokens.CriarAtomico(
                identidade.Identificador,
                Guid.NewGuid(),
                tokens.TokenRenovacao,
                agora.UtcDateTime,
                tokens.ExpiraTokenRenovacaoEm.UtcDateTime,
                tokenCancelamento);
            if (!persistido)
            {
                return Resultado<TokensAutenticacao>.CriarFalha(ErroCredenciaisInvalidas);
            }

            return Resultado<TokensAutenticacao>.CriarSucesso(tokens);
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoAutenticacao),
                nameof(Autenticar),
                "Não foi possível concluir a autenticação.",
                excecao);
            return Resultado<TokensAutenticacao>.CriarFalha(ErroFalhaInterna);
        }
    }
}
