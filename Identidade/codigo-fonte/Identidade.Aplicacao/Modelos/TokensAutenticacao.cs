namespace Identidade.Aplicacao.Modelos;

public sealed record TokensAutenticacao(
    string TokenAcesso,
    DateTimeOffset ExpiraTokenAcessoEm,
    string TokenRenovacao,
    DateTimeOffset ExpiraTokenRenovacaoEm);
