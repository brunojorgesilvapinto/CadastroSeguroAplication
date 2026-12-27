namespace Identidade.Aplicacao.Modelos;

public sealed record SolicitacaoAutenticacao(
    string IdentificadorAcesso,
    string Senha);
