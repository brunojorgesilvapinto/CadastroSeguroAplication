using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Usuarios.API.Configuracao;
using Usuarios.API.Modelos;
using Usuarios.Aplicacao;
using Usuarios.Aplicacao.Modelos;
using Usuarios.Aplicacao.Servicos;

namespace Usuarios.API.Controladores;

/// <summary>Expõe o contrato HTTP para criação de perfil por serviço autorizado.</summary>
[ApiController]
[Route("api/v1/usuarios")]
[Authorize(Policy = ConfiguracaoAutenticacaoServico.PoliticaCriarPerfil)]
[Consumes("application/json")]
public sealed class ControladorUsuarios : ControllerBase
{
    private readonly IServicoCriacaoPerfil _servicoCriacaoPerfil;

    /// <summary>Inicializa o controlador com o serviço de criação de perfil.</summary>
    /// <param name="servicoCriacaoPerfil">Serviço da Aplicação que executa o caso de uso.</param>
    public ControladorUsuarios(IServicoCriacaoPerfil servicoCriacaoPerfil)
    {
        _servicoCriacaoPerfil = servicoCriacaoPerfil
            ?? throw new ArgumentNullException(nameof(servicoCriacaoPerfil));
    }

    /// <summary>Cria um perfil para o identificador de identidade recebido.</summary>
    /// <remarks>
    /// Requer JWT de serviço RS256 autorizado e o header `Idempotency-Key` com GUID no formato D.
    /// O corpo aceita somente a propriedade `IdentidadeId`. Criação retorna 201; repetição idempotente retorna 200.
    /// Ambas as respostas de sucesso não contêm corpo.
    /// </remarks>
    /// <param name="chaveIdempotencia">Identificador GUID D do evento estável da Outbox.</param>
    /// <param name="requisicao">Solicitação contendo somente `IdentidadeId`.</param>
    /// <param name="tokenCancelamento">Token de cancelamento da requisição HTTP.</param>
    /// <returns>Status definido pelo resultado da Aplicação.</returns>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Criar(
        [FromHeader(Name = "Idempotency-Key")] string? chaveIdempotencia,
        [FromBody] RequisicaoCriacaoPerfilHttp requisicao,
        CancellationToken tokenCancelamento)
    {
        var resultado = await _servicoCriacaoPerfil.CriarPerfilAsync(
            new SolicitacaoCriacaoPerfil(requisicao.IdentidadeId ?? Guid.Empty, chaveIdempotencia),
            tokenCancelamento);

        if (resultado.Sucesso)
        {
            return resultado.Valor switch
            {
                ResultadoCriacaoPerfil.Criado => StatusCode(StatusCodes.Status201Created),
                ResultadoCriacaoPerfil.RepeticaoIdempotente => StatusCode(StatusCodes.Status200OK),
                _ => throw new InvalidOperationException("A Aplicação retornou um resultado de criação desconhecido.")
            };
        }

        var erro = resultado.Erros.Single();
        var codigoStatus = erro.Categoria switch
        {
            CategoriaErroAplicacao.Validacao => StatusCodes.Status400BadRequest,
            CategoriaErroAplicacao.Conflito => StatusCodes.Status409Conflict,
            CategoriaErroAplicacao.FalhaTransitoria => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError
        };

        if (erro.TentarNovamenteEmUtc is { } tentarNovamenteEmUtc)
        {
            var segundos = Math.Max(1, (int)Math.Ceiling((tentarNovamenteEmUtc - DateTimeOffset.UtcNow).TotalSeconds));
            Response.Headers.RetryAfter = segundos.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return Problem(
            statusCode: codigoStatus,
            title: ObterTituloErro(codigoStatus),
            detail: erro.Mensagem,
            instance: HttpContext.Request.Path);
    }

    private static string ObterTituloErro(int codigoStatus) => codigoStatus switch
    {
        StatusCodes.Status400BadRequest => "Solicitação inválida",
        StatusCodes.Status409Conflict => "Conflito na criação do perfil",
        StatusCodes.Status503ServiceUnavailable => "Serviço temporariamente indisponível",
        _ => "Não foi possível processar a solicitação"
    };
}
