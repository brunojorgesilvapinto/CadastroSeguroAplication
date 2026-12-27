namespace Identidade.Aplicacao.Modelos;

public enum ResultadoRotacaoToken
{
    Rotacionado,
    NaoEncontrado,
    Expirado,
    Revogado,
    IdentidadeInativa,
    ReutilizacaoDetectada
}
