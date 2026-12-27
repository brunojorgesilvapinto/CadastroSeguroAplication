namespace Identidade.Dominio;

public sealed class RegistroTokenRenovacao
{
    private RegistroTokenRenovacao()
    {
    }

    public RegistroTokenRenovacao(
        Guid identificador,
        Guid identificadorIdentidade,
        Guid identificadorFamilia,
        string hashToken,
        DateTime criadoEmUtc,
        DateTime expiraEmUtc)
    {
        if (identificador == Guid.Empty || identificadorIdentidade == Guid.Empty || identificadorFamilia == Guid.Empty)
        {
            throw new ArgumentException("Os identificadores do token de renovação são obrigatórios.");
        }

        if (string.IsNullOrWhiteSpace(hashToken))
        {
            throw new ArgumentException("O hash do token de renovação é obrigatório.", nameof(hashToken));
        }

        Identificador = identificador;
        IdentificadorIdentidade = identificadorIdentidade;
        IdentificadorFamilia = identificadorFamilia;
        HashToken = hashToken;
        CriadoEmUtc = DateTime.SpecifyKind(criadoEmUtc, DateTimeKind.Utc);
        ExpiraEmUtc = DateTime.SpecifyKind(expiraEmUtc, DateTimeKind.Utc);
    }

    public Guid Identificador { get; private set; }

    public Guid IdentificadorIdentidade { get; private set; }

    public Guid IdentificadorFamilia { get; private set; }

    public string HashToken { get; private set; } = string.Empty;

    public DateTime CriadoEmUtc { get; private set; }

    public DateTime ExpiraEmUtc { get; private set; }

    public DateTime? RevogadoEmUtc { get; private set; }

    public Guid? IdentificadorSubstituto { get; private set; }

    public void Substituir(Guid identificadorSubstituto, DateTime agoraUtc)
    {
        if (RevogadoEmUtc is not null || IdentificadorSubstituto is not null)
        {
            throw new InvalidOperationException("O token de renovação já foi utilizado ou revogado.");
        }

        if (identificadorSubstituto == Guid.Empty)
        {
            throw new ArgumentException("O identificador do token substituto não pode ser vazio.", nameof(identificadorSubstituto));
        }

        IdentificadorSubstituto = identificadorSubstituto;
        RevogadoEmUtc = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
    }

    public void Revogar(DateTime agoraUtc)
    {
        RevogadoEmUtc ??= DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
    }
}
