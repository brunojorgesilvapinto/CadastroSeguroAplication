using Usuarios.Aplicacao.Contratos;
using Usuarios.Aplicacao.Modelos;
using Usuarios.Dominio;

namespace Usuarios.Aplicacao.Servicos;

public sealed class ServicoCriacaoPerfil : IServicoCriacaoPerfil
{
    private readonly IRepositorioPerfis _repositorioPerfis;
    private readonly IRegistroEventos _registroEventos;

    public ServicoCriacaoPerfil(
        IRepositorioPerfis repositorioPerfis,
        IRegistroEventos registroEventos)
    {
        _repositorioPerfis = repositorioPerfis ?? throw new ArgumentNullException(nameof(repositorioPerfis));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
    }

    public async Task<Resultado<ResultadoCriacaoPerfil>> CriarPerfilAsync(
        SolicitacaoCriacaoPerfil solicitacao,
        CancellationToken tokenCancelamento)
    {
        try
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(solicitacao);

            if (solicitacao.IdentidadeId == Guid.Empty)
            {
                return CriarFalhaValidacao(
                    "IdentidadeIdInvalido",
                    "O identificador da identidade deve ser um GUID não vazio.");
            }

            if (!TentarObterChave(solicitacao.ChaveIdempotencia, out var identificadorOperacao))
            {
                return CriarFalhaValidacao(
                    "ChaveIdempotenciaInvalida",
                    "O header Idempotency-Key deve conter um GUID não vazio no formato D.");
            }

            var perfil = PerfilUsuario.Criar(solicitacao.IdentidadeId);
            var resultadoPersistencia = await _repositorioPerfis.CriarAtomicoAsync(
                perfil,
                identificadorOperacao,
                tokenCancelamento);

            return resultadoPersistencia switch
            {
                ResultadoPersistenciaPerfil.Criado =>
                    Resultado<ResultadoCriacaoPerfil>.CriarSucesso(ResultadoCriacaoPerfil.Criado),
                ResultadoPersistenciaPerfil.RepeticaoIdempotente =>
                    Resultado<ResultadoCriacaoPerfil>.CriarSucesso(ResultadoCriacaoPerfil.RepeticaoIdempotente),
                ResultadoPersistenciaPerfil.Conflito => Resultado<ResultadoCriacaoPerfil>.CriarFalha(
                    new ErroAplicacao(
                        CategoriaErroAplicacao.Conflito,
                        "ConflitoCriacaoPerfil",
                        "A chave de idempotência ou a identidade já está associada a outro conteúdo.")),
                ResultadoPersistenciaPerfil.FalhaTransitoria => Resultado<ResultadoCriacaoPerfil>.CriarFalha(
                    new ErroAplicacao(
                        CategoriaErroAplicacao.FalhaTransitoria,
                        "BancoTemporariamenteIndisponivel",
                        "A persistência do perfil está temporariamente indisponível.")),
                _ => throw new InvalidOperationException("O repositório retornou um resultado desconhecido.")
            };
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoCriacaoPerfil),
                nameof(CriarPerfilAsync),
                "Não foi possível processar a criação do perfil.",
                excecao);

            return Resultado<ResultadoCriacaoPerfil>.CriarFalha(
                new ErroAplicacao(
                    CategoriaErroAplicacao.Interna,
                    "FalhaCriacaoPerfil",
                    "Não foi possível processar a solicitação."));
        }
    }

    private static bool TentarObterChave(string? valor, out Guid identificadorOperacao)
    {
        identificadorOperacao = Guid.Empty;
        return valor is { Length: 36 }
            && string.Equals(valor, valor.Trim(), StringComparison.Ordinal)
            && Guid.TryParseExact(valor, "D", out identificadorOperacao)
            && identificadorOperacao != Guid.Empty;
    }

    private static Resultado<ResultadoCriacaoPerfil> CriarFalhaValidacao(string codigo, string mensagem) =>
        Resultado<ResultadoCriacaoPerfil>.CriarFalha(
            new ErroAplicacao(CategoriaErroAplicacao.Validacao, codigo, mensagem));
}
