namespace Identidade.Aplicacao.Testes;

public sealed class TestesResultado
{
    [Fact]
    public void ResultadoDeSucessoMantemValorESemErros()
    {
        var resultado = Resultado<string>.CriarSucesso("concluído");

        Assert.True(resultado.Sucesso);
        Assert.Equal("concluído", resultado.Valor);
        Assert.Empty(resultado.Erros);
    }

    [Fact]
    public void ResultadoDeFalhaMantemErrosESemValor()
    {
        var resultado = Resultado<string>.CriarFalha(
            new ErroAplicacao(CategoriaErroAplicacao.Validacao, "ErroValidacao", "Falha de validação."),
            new ErroAplicacao(CategoriaErroAplicacao.Conflito, "OutroErro", "Outra falha."));

        Assert.False(resultado.Sucesso);
        Assert.Null(resultado.Valor);
        Assert.Equal(new[] { CategoriaErroAplicacao.Validacao, CategoriaErroAplicacao.Conflito }, resultado.Erros.Select(erro => erro.Categoria));
        Assert.Equal(new[] { "Falha de validação.", "Outra falha." }, resultado.Erros.Select(erro => erro.Mensagem));
    }

    [Fact]
    public void ResultadoDeSucessoRejeitaValorNulo()
    {
        var excecao = Assert.Throws<ArgumentNullException>(
            () => Resultado<string>.CriarSucesso(null!));

        Assert.StartsWith("O valor de sucesso é obrigatório.", excecao.Message);
    }

    [Fact]
    public void ResultadoDeFalhaRejeitaListaVazia()
    {
        Assert.Throws<ArgumentException>(() => Resultado<string>.CriarFalha());
    }

    [Fact]
    public void ErroDeAplicacaoRejeitaCodigoVazio()
    {
        Assert.Throws<ArgumentException>(() => new ErroAplicacao(
            CategoriaErroAplicacao.Validacao,
            " ",
            "Mensagem válida."));
    }

}
