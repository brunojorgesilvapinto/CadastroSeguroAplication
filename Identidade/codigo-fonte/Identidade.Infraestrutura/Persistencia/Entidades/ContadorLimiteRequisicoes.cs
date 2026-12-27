namespace Identidade.Infraestrutura.Persistencia.Entidades;

public sealed class ContadorLimiteRequisicoes
{
    private ContadorLimiteRequisicoes()
    {
    }

    public ContadorLimiteRequisicoes(
        string identificadorParticao,
        DateTime inicioJanelaUtc,
        DateTime fimJanelaUtc)
    {
        IdentificadorParticao = identificadorParticao;
        InicioJanelaUtc = DateTime.SpecifyKind(inicioJanelaUtc, DateTimeKind.Utc);
        FimJanelaUtc = DateTime.SpecifyKind(fimJanelaUtc, DateTimeKind.Utc);
        Quantidade = 0;
        ExpiraEmUtc = FimJanelaUtc.AddDays(1);
    }

    public string IdentificadorParticao { get; private set; } = string.Empty;

    public DateTime InicioJanelaUtc { get; private set; }

    public DateTime FimJanelaUtc { get; private set; }

    public DateTime ExpiraEmUtc { get; private set; }

    public int Quantidade { get; private set; }

    public void IniciarJanela(DateTime inicioJanelaUtc, DateTime fimJanelaUtc)
    {
        InicioJanelaUtc = DateTime.SpecifyKind(inicioJanelaUtc, DateTimeKind.Utc);
        FimJanelaUtc = DateTime.SpecifyKind(fimJanelaUtc, DateTimeKind.Utc);
        ExpiraEmUtc = FimJanelaUtc.AddDays(1);
        Quantidade = 0;
    }

    public void RegistrarConsumo()
    {
        Quantidade++;
    }
}
