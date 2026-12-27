using Identidade.Aplicacao;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;

namespace Identidade.Infraestrutura.Seguranca;

internal sealed class ServicoConsultaChavesPublicas : IConsultaChavesPublicas
{
    private readonly FonteChavesJwt _fonteChaves;
    private readonly FonteChaveTokenAcesso _fonteChaveTokenAcesso;
    private readonly IRegistroEventos _registroEventos;

    internal ServicoConsultaChavesPublicas(
        FonteChavesJwt fonteChaves,
        FonteChaveTokenAcesso fonteChaveTokenAcesso,
        IRegistroEventos registroEventos)
    {
        _fonteChaves = fonteChaves ?? throw new ArgumentNullException(nameof(fonteChaves));
        _fonteChaveTokenAcesso = fonteChaveTokenAcesso
            ?? throw new ArgumentNullException(nameof(fonteChaveTokenAcesso));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
    }

    public Task<Resultado<DocumentoChavesPublicas>> Consultar(CancellationToken tokenCancelamento)
    {
        try
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            var chaves = _fonteChaves.CriarDocumentoPublico().Chaves.ToList();
            var identificadores = chaves.Select(chave => chave.IdentificadorChave).ToHashSet(StringComparer.Ordinal);
            foreach (var chave in _fonteChaveTokenAcesso.CriarChavesPublicas())
            {
                if (!identificadores.Add(chave.IdentificadorChave))
                {
                    throw new InvalidOperationException("Os identificadores de chave publicados no JWKS devem ser únicos.");
                }

                chaves.Add(chave);
            }

            return Task.FromResult(Resultado<DocumentoChavesPublicas>.CriarSucesso(
                new DocumentoChavesPublicas(chaves.AsReadOnly())));
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoConsultaChavesPublicas),
                nameof(Consultar),
                "Não foi possível disponibilizar as chaves públicas de serviço.",
                excecao);

            return Task.FromResult(Resultado<DocumentoChavesPublicas>.CriarFalha(
                new ErroAplicacao(
                    CategoriaErroAplicacao.Interna,
                    "ChavesPublicasIndisponiveis",
                    "As chaves públicas de serviço não estão disponíveis.")));
        }
    }
}
