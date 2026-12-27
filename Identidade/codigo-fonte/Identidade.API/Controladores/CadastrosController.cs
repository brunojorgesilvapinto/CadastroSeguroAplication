using System.ComponentModel.DataAnnotations;
using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;
using Microsoft.AspNetCore.Mvc;

namespace Identidade.API.Controladores;

[ApiController]
[Route("api/v1/cadastros")]
public sealed class CadastrosController : ControllerBase
{
    private readonly IServicoCadastroIdentidade _servicoCadastro;
    private readonly IServicoConsultaCadastro _servicoConsulta;

    public CadastrosController(
        IServicoCadastroIdentidade servicoCadastro,
        IServicoConsultaCadastro servicoConsulta)
    {
        _servicoCadastro = servicoCadastro ?? throw new ArgumentNullException(nameof(servicoCadastro));
        _servicoConsulta = servicoConsulta ?? throw new ArgumentNullException(nameof(servicoConsulta));
    }

    /// <summary>Cria uma identidade e solicita a criação idempotente do perfil.</summary>
    [HttpPost]
    [LimitarRequisicoes("cadastro")]
    [ProducesResponseType(typeof(RespostaCadastroHttp), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(RespostaCadastroHttp), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Cadastrar(
        [FromHeader(Name = "Idempotency-Key")] string? chaveIdempotencia,
        [FromBody] RequisicaoCadastroHttp requisicao,
        CancellationToken tokenCancelamento)
    {
        var resultado = await _servicoCadastro.Cadastrar(
            new SolicitacaoCadastroIdentidade(
                requisicao.IdentificadorAcesso,
                requisicao.Senha,
                chaveIdempotencia ?? string.Empty),
            tokenCancelamento);

        if (!resultado.Sucesso)
        {
            return CriarRespostaErro(resultado.Erros);
        }

        var resposta = new RespostaCadastroHttp(
            resultado.Valor!.IdentificadorIdentidade,
            resultado.Valor.Situacao,
            resultado.Valor.SegredoConsulta);
        var rotaConsulta = new { identificadorIdentidade = resposta.IdentificadorIdentidade };

        return resposta.Situacao == SituacaoCadastro.Ativo
            ? CreatedAtAction(nameof(ConsultarStatus), rotaConsulta, resposta)
            : AcceptedAtAction(nameof(ConsultarStatus), rotaConsulta, resposta);
    }

    /// <summary>Consulta o estado do cadastro com o segredo de consulta emitido na criação.</summary>
    [HttpGet("{identificadorIdentidade:guid}/status")]
    [LimitarRequisicoes("consulta-cadastro")]
    [ProducesResponseType(typeof(RespostaConsultaCadastroHttp), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ConsultarStatus(
        Guid identificadorIdentidade,
        [FromHeader(Name = "X-Segredo-Consulta")] string? segredoConsulta,
        CancellationToken tokenCancelamento)
    {
        var resultado = await _servicoConsulta.Consultar(
            new SolicitacaoConsultaCadastro(identificadorIdentidade, segredoConsulta ?? string.Empty),
            tokenCancelamento);

        if (!resultado.Sucesso)
        {
            return CriarRespostaErro(resultado.Erros);
        }

        return Ok(new RespostaConsultaCadastroHttp(
            resultado.Valor!.IdentificadorIdentidade,
            resultado.Valor.Situacao));
    }

    private ObjectResult CriarRespostaErro(IReadOnlyList<ErroAplicacao> erros)
    {
        var primeiroErro = erros[0];
        var detalhe = string.Join(" ", erros.Select(erro => erro.Mensagem));

        return primeiroErro.Categoria switch
        {
            CategoriaErroAplicacao.Validacao => Problem(detail: detalhe, statusCode: StatusCodes.Status400BadRequest, title: "Solicitação inválida"),
            CategoriaErroAplicacao.Conflito => Problem(detail: detalhe, statusCode: StatusCodes.Status409Conflict, title: "Conflito na solicitação"),
            CategoriaErroAplicacao.FalhaTransitoria => Problem(detail: detalhe, statusCode: StatusCodes.Status503ServiceUnavailable, title: "Serviço temporariamente indisponível"),
            CategoriaErroAplicacao.FalhaPermanente => Problem(detail: detalhe, statusCode: StatusCodes.Status404NotFound, title: "Cadastro não encontrado"),
            _ => Problem(detail: detalhe, statusCode: StatusCodes.Status500InternalServerError, title: "Falha interna")
        };
    }
}

/// <summary>Dados necessários para solicitar o cadastro de uma identidade.</summary>
public sealed record RequisicaoCadastroHttp
{
    /// <summary>Identificador de acesso escolhido pelo usuário.</summary>
    [Required, MaxLength(256)]
    public required string IdentificadorAcesso { get; init; }

    /// <summary>Senha apresentada para a identidade.</summary>
    [Required]
    public required string Senha { get; init; }
}

/// <summary>Resultado da criação de uma identidade.</summary>
public sealed record RespostaCadastroHttp(
    Guid IdentificadorIdentidade,
    SituacaoCadastro Situacao,
    string SegredoConsulta);

/// <summary>Resultado de uma consulta segura do estado do cadastro.</summary>
public sealed record RespostaConsultaCadastroHttp(
    Guid IdentificadorIdentidade,
    SituacaoCadastro Situacao);
