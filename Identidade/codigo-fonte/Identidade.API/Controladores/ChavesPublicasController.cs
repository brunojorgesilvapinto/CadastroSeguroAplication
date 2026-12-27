using Identidade.Aplicacao.Contratos;
using Microsoft.AspNetCore.Mvc;

namespace Identidade.API.Controladores;

[ApiController]
[Route(".well-known/jwks.json")]
public sealed class ChavesPublicasController : ControllerBase
{
    private readonly IConsultaChavesPublicas _consultaChaves;

    public ChavesPublicasController(IConsultaChavesPublicas consultaChaves)
    {
        _consultaChaves = consultaChaves
            ?? throw new ArgumentNullException(nameof(consultaChaves));
    }

    [HttpGet]
    public async Task<IActionResult> Obter(CancellationToken tokenCancelamento)
    {
        var resultado = await _consultaChaves.Consultar(tokenCancelamento);
        if (!resultado.Sucesso)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        Response.Headers["Cache-Control"] = "public, max-age=60";
        return Ok(resultado.Valor);
    }
}
