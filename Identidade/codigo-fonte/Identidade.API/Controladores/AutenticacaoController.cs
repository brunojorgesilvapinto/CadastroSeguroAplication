using System.ComponentModel.DataAnnotations;
using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Identidade.API.Controladores;

[ApiController]
[Route("api/v1/autenticacao")]
[AllowAnonymous]
public sealed class AutenticacaoController : ControllerBase
{
    private readonly IServicoAutenticacao _servicoAutenticacao;
    private readonly IServicoTokensRenovacao _servicoTokensRenovacao;

    public AutenticacaoController(
        IServicoAutenticacao servicoAutenticacao,
        IServicoTokensRenovacao servicoTokensRenovacao)
    {
        _servicoAutenticacao = servicoAutenticacao
            ?? throw new ArgumentNullException(nameof(servicoAutenticacao));
        _servicoTokensRenovacao = servicoTokensRenovacao
            ?? throw new ArgumentNullException(nameof(servicoTokensRenovacao));
    }

    /// <summary>Autentica uma identidade ativa e emite tokens.</summary>
    [HttpPost]
    [LimitarRequisicoes("autenticacao")]
    [ProducesResponseType(typeof(RespostaTokensAutenticacaoHttp), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Autenticar(
        [FromBody] RequisicaoAutenticacaoHttp requisicao,
        CancellationToken tokenCancelamento)
    {
        var resultado = await _servicoAutenticacao.Autenticar(
            new SolicitacaoAutenticacao(requisicao.IdentificadorAcesso, requisicao.Senha),
            tokenCancelamento);
        return resultado.Sucesso
            ? Ok(MapearTokens(resultado.Valor!))
            : CriarRespostaErro(resultado.Erros);
    }

    /// <summary>Rotaciona um token de renovação e emite um novo par de tokens.</summary>
    [HttpPost("renovar")]
    [LimitarRequisicoes("refresh-tokens")]
    [ProducesResponseType(typeof(RespostaTokensAutenticacaoHttp), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Renovar(
        [FromBody] RequisicaoRenovacaoHttp requisicao,
        CancellationToken tokenCancelamento)
    {
        var resultado = await _servicoTokensRenovacao.Renovar(requisicao.TokenRenovacao, tokenCancelamento);
        return resultado.Sucesso
            ? Ok(MapearTokens(resultado.Valor!))
            : CriarRespostaErro(resultado.Erros);
    }

    /// <summary>Revoga a família associada ao token de renovação apresentado.</summary>
    [HttpPost("revogar")]
    [LimitarRequisicoes("refresh-tokens")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Revogar(
        [FromBody] RequisicaoRenovacaoHttp requisicao,
        CancellationToken tokenCancelamento)
    {
        var resultado = await _servicoTokensRenovacao.Revogar(requisicao.TokenRenovacao, tokenCancelamento);
        return resultado.Sucesso ? NoContent() : CriarRespostaErro(resultado.Erros);
    }

    private ObjectResult CriarRespostaErro(IReadOnlyList<ErroAplicacao> erros)
    {
        var erro = erros[0];
        var detalhe = string.Join(" ", erros.Select(item => item.Mensagem));
        var status = erro.Categoria switch
        {
            CategoriaErroAplicacao.Validacao => StatusCodes.Status400BadRequest,
            CategoriaErroAplicacao.FalhaPermanente => StatusCodes.Status401Unauthorized,
            CategoriaErroAplicacao.Conflito => StatusCodes.Status409Conflict,
            CategoriaErroAplicacao.FalhaTransitoria => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError
        };
        var titulo = status switch
        {
            StatusCodes.Status400BadRequest => "Solicitação inválida",
            StatusCodes.Status401Unauthorized => "Credenciais inválidas",
            StatusCodes.Status409Conflict => "Conflito na solicitação",
            StatusCodes.Status503ServiceUnavailable => "Serviço temporariamente indisponível",
            _ => "Falha interna"
        };

        return Problem(detail: detalhe, statusCode: status, title: titulo);
    }

    private static RespostaTokensAutenticacaoHttp MapearTokens(TokensAutenticacao tokens) =>
        new(tokens.TokenAcesso, tokens.ExpiraTokenAcessoEm, tokens.TokenRenovacao, tokens.ExpiraTokenRenovacaoEm);
}

/// <summary>Credenciais apresentadas para autenticação.</summary>
public sealed record RequisicaoAutenticacaoHttp
{
    /// <summary>Identificador de acesso da identidade.</summary>
    [Required, MaxLength(256)]
    public required string IdentificadorAcesso { get; init; }

    /// <summary>Senha da identidade.</summary>
    [Required]
    public required string Senha { get; init; }
}

/// <summary>Token de renovação apresentado para rotacionar ou revogar a sessão.</summary>
public sealed record RequisicaoRenovacaoHttp
{
    /// <summary>Valor secreto e opaco do token de renovação.</summary>
    [Required]
    public required string TokenRenovacao { get; init; }
}

/// <summary>Tokens retornados após autenticação ou renovação.</summary>
public sealed record RespostaTokensAutenticacaoHttp(
    string TokenAcesso,
    DateTimeOffset ExpiraTokenAcessoEm,
    string TokenRenovacao,
    DateTimeOffset ExpiraTokenRenovacaoEm);
