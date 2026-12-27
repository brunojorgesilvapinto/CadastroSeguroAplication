namespace Identidade.Infraestrutura.Persistencia.Entidades;

public sealed class EventoCaixaSaida
{
    private EventoCaixaSaida()
    {
    }

    public EventoCaixaSaida(Guid identificadorOperacao, Guid identificadorIdentidade, DateTime criadoEmUtc)
    {
        IdentificadorOperacao = identificadorOperacao;
        IdentificadorIdentidade = identificadorIdentidade;
        Situacao = SituacaoEventoCaixaSaida.Pendente;
        CriadoEmUtc = DateTime.SpecifyKind(criadoEmUtc, DateTimeKind.Utc);
        ProximaTentativaEmUtc = DateTime.SpecifyKind(criadoEmUtc, DateTimeKind.Utc);
    }

    public Guid IdentificadorOperacao { get; private set; }

    public Guid IdentificadorIdentidade { get; private set; }

    public SituacaoEventoCaixaSaida Situacao { get; private set; }

    public DateTime CriadoEmUtc { get; private set; }

    public DateTime ProximaTentativaEmUtc { get; private set; }

    public int QuantidadeTentativas { get; private set; }

    public string? IdentificadorConcessao { get; private set; }

    public DateTime? ConcessaoExpiraEmUtc { get; private set; }

    public DateTime? FinalizadoEmUtc { get; private set; }

    public Dominio.ContaIdentidade Identidade { get; private set; } = null!;

    public void Reagendar(DateTime proximaTentativaEmUtc)
    {
        Situacao = SituacaoEventoCaixaSaida.Pendente;
        ProximaTentativaEmUtc = DateTime.SpecifyKind(proximaTentativaEmUtc, DateTimeKind.Utc);
        IdentificadorConcessao = null;
        ConcessaoExpiraEmUtc = null;
    }

    public void Concluir(DateTime finalizadoEmUtc)
    {
        Situacao = SituacaoEventoCaixaSaida.Concluido;
        FinalizadoEmUtc = DateTime.SpecifyKind(finalizadoEmUtc, DateTimeKind.Utc);
        IdentificadorConcessao = null;
        ConcessaoExpiraEmUtc = null;
    }

    public void EncaminharParaRevisao(DateTime finalizadoEmUtc)
    {
        Situacao = SituacaoEventoCaixaSaida.RevisaoNecessaria;
        FinalizadoEmUtc = DateTime.SpecifyKind(finalizadoEmUtc, DateTimeKind.Utc);
        IdentificadorConcessao = null;
        ConcessaoExpiraEmUtc = null;
    }
}
