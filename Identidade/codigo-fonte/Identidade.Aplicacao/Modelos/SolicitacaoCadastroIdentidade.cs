namespace Identidade.Aplicacao.Modelos;

public sealed record SolicitacaoCadastroIdentidade(
    string IdentificadorAcesso,
    string Senha,
    string ChaveIdempotencia);
