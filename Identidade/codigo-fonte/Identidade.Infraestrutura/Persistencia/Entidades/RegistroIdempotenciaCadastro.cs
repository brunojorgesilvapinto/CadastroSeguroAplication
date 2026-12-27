namespace Identidade.Infraestrutura.Persistencia.Entidades;

public sealed class RegistroIdempotenciaCadastro
{
    private RegistroIdempotenciaCadastro()
    {
    }

    public RegistroIdempotenciaCadastro(
        Guid identificador,
        Guid identificadorIdentidade,
        string hashChave,
        string impressaoDigitalSolicitacao,
        string versaoChaveImpressao,
        string verificadorSegredoConsulta,
        string segredoConsultaProtegido,
        DateTime criadoEmUtc,
        DateTime expiraEmUtc)
    {
        Identificador = identificador;
        IdentificadorIdentidade = identificadorIdentidade;
        HashChave = hashChave;
        ImpressaoDigitalSolicitacao = impressaoDigitalSolicitacao;
        VersaoChaveImpressao = versaoChaveImpressao;
        VerificadorSegredoConsulta = verificadorSegredoConsulta;
        SegredoConsultaProtegido = segredoConsultaProtegido;
        CriadoEmUtc = DateTime.SpecifyKind(criadoEmUtc, DateTimeKind.Utc);
        ExpiraEmUtc = DateTime.SpecifyKind(expiraEmUtc, DateTimeKind.Utc);
    }

    public Guid Identificador { get; private set; }

    public Guid IdentificadorIdentidade { get; private set; }

    public string HashChave { get; private set; } = string.Empty;

    public string ImpressaoDigitalSolicitacao { get; private set; } = string.Empty;

    public string VersaoChaveImpressao { get; private set; } = string.Empty;

    public string VerificadorSegredoConsulta { get; private set; } = string.Empty;

    public string? SegredoConsultaProtegido { get; private set; }

    public DateTime CriadoEmUtc { get; private set; }

    public DateTime ExpiraEmUtc { get; private set; }

    public Dominio.ContaIdentidade Identidade { get; private set; } = null!;
}
