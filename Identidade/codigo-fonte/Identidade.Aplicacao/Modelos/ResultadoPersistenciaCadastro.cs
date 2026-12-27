namespace Identidade.Aplicacao.Modelos;

public enum ResultadoPersistenciaCadastro
{
    Salvo,
    ChaveIdempotenciaEmUso,
    IdentificadorAcessoEmUso
}
