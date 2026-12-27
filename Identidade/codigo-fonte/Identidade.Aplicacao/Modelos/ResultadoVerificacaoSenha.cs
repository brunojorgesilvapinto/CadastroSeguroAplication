namespace Identidade.Aplicacao.Modelos;

public sealed record ResultadoVerificacaoSenha(bool SenhaValida, bool RehashNecessario);
