namespace Identidade.Dominio.Testes;

public sealed class TestesContaIdentidade
{
    [Fact]
    public void NovaContaIniciaPendenteENaoPodeAutenticar()
    {
        var conta = CriarConta();

        Assert.Equal(SituacaoCadastro.Pendente, conta.Situacao);
        Assert.False(conta.PodeAutenticar);
        Assert.Throws<InvalidOperationException>(conta.GarantirQuePodeAutenticar);
    }

    [Fact]
    public void ContaPendentePodeSerAtivadaEAutenticar()
    {
        var conta = CriarConta();

        conta.Ativar();

        Assert.Equal(SituacaoCadastro.Ativo, conta.Situacao);
        Assert.True(conta.PodeAutenticar);
        conta.GarantirQuePodeAutenticar();
    }

    [Fact]
    public void ContaPendentePodeSerEncaminhadaParaRevisaoENaoPodeAutenticar()
    {
        var conta = CriarConta();

        conta.MarcarParaRevisao();

        Assert.Equal(SituacaoCadastro.RevisaoNecessaria, conta.Situacao);
        Assert.False(conta.PodeAutenticar);
        Assert.Throws<InvalidOperationException>(conta.GarantirQuePodeAutenticar);
    }

    [Fact]
    public void ContaAtivaNaoPodeSerEncaminhadaParaRevisao()
    {
        var conta = CriarConta();
        conta.Ativar();

        Assert.Throws<InvalidOperationException>(conta.MarcarParaRevisao);
        Assert.Equal(SituacaoCadastro.Ativo, conta.Situacao);
    }

    [Fact]
    public void ContaEmRevisaoNaoPodeSerAtivada()
    {
        var conta = CriarConta();
        conta.MarcarParaRevisao();

        Assert.Throws<InvalidOperationException>(conta.Ativar);
        Assert.Equal(SituacaoCadastro.RevisaoNecessaria, conta.Situacao);
    }

    [Fact]
    public void ContaEmRevisaoNaoPodeSerEncaminhadaParaRevisaoNovamente()
    {
        var conta = CriarConta();
        conta.MarcarParaRevisao();

        Assert.Throws<InvalidOperationException>(conta.MarcarParaRevisao);
        Assert.Equal(SituacaoCadastro.RevisaoNecessaria, conta.Situacao);
    }

    [Fact]
    public void ConstrutorRejeitaIdentificadorVazio()
    {
        Assert.Throws<ArgumentException>(() => new ContaIdentidade(Guid.Empty, "acesso", "hash-da-senha"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ConstrutorRejeitaHashDeSenhaVazio(string hashSenha)
    {
        Assert.Throws<ArgumentException>(() => new ContaIdentidade(Guid.NewGuid(), "acesso", hashSenha));
    }

    [Fact]
    public void ConstrutorNormalizaIdentificadorDeAcessoSemDiferenciarMaiusculas()
    {
        var conta = new ContaIdentidade(Guid.NewGuid(), "Ana.Exemplo", "hash-da-senha");

        Assert.Equal("ANA.EXEMPLO", conta.IdentificadorAcesso);
    }

    [Fact]
    public void ConstrutorRejeitaIdentificadorDeAcessoVazio()
    {
        Assert.Throws<ArgumentException>(() => new ContaIdentidade(Guid.NewGuid(), " ", "hash-da-senha"));
    }

    private static ContaIdentidade CriarConta() => new(Guid.NewGuid(), "acesso", "hash-da-senha");
}
