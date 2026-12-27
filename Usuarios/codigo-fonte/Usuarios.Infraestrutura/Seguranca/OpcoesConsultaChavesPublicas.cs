namespace Usuarios.Infraestrutura.Seguranca;

public sealed record OpcoesConsultaChavesPublicas(
    Uri Endereco,
    int TempoLimiteSegundos,
    int RetryAfterSegundos);
