namespace Identidade.Dominio;

public sealed class ContaIdentidade
{
    public ContaIdentidade(Guid identificador, string identificadorAcesso, string hashSenha)
    {
        if (identificador == Guid.Empty)
        {
            throw new ArgumentException("O identificador da identidade não pode ser vazio.", nameof(identificador));
        }

        if (string.IsNullOrWhiteSpace(identificadorAcesso))
        {
            throw new ArgumentException("O identificador de acesso é obrigatório.", nameof(identificadorAcesso));
        }

        if (string.IsNullOrWhiteSpace(hashSenha))
        {
            throw new ArgumentException("O hash da senha é obrigatório.", nameof(hashSenha));
        }

        Identificador = identificador;
        IdentificadorAcesso = NormalizarIdentificadorAcesso(identificadorAcesso);
        HashSenha = hashSenha;
        Situacao = SituacaoCadastro.Pendente;
    }

    public Guid Identificador { get; }

    public string IdentificadorAcesso { get; }

    public string HashSenha { get; }

    public SituacaoCadastro Situacao { get; private set; }

    public bool PodeAutenticar => Situacao == SituacaoCadastro.Ativo;

    public void GarantirQuePodeAutenticar()
    {
        if (!PodeAutenticar)
        {
            throw new InvalidOperationException("Somente identidades ativas podem autenticar.");
        }
    }

    public void Ativar()
    {
        GarantirSituacaoPendente();
        Situacao = SituacaoCadastro.Ativo;
    }

    public void MarcarParaRevisao()
    {
        GarantirSituacaoPendente();
        Situacao = SituacaoCadastro.RevisaoNecessaria;
    }

    public static string NormalizarIdentificadorAcesso(string identificadorAcesso)
    {
        if (string.IsNullOrWhiteSpace(identificadorAcesso))
        {
            throw new ArgumentException("O identificador de acesso é obrigatório.", nameof(identificadorAcesso));
        }

        return identificadorAcesso.ToUpperInvariant();
    }

    private void GarantirSituacaoPendente()
    {
        if (Situacao != SituacaoCadastro.Pendente)
        {
            throw new InvalidOperationException("A transição só é permitida para identidades pendentes.");
        }
    }
}
