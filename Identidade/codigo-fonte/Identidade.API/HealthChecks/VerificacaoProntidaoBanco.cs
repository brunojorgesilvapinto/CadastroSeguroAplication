using Identidade.Aplicacao.Contratos;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Identidade.API.HealthChecks;

public sealed class VerificacaoProntidaoBanco : IHealthCheck
{
    private readonly IRepositorioDisponibilidadeBanco _repositorio;
    private readonly IRegistroEventos _registroEventos;
    private readonly TimeSpan _tempoLimite;

    public VerificacaoProntidaoBanco(
        IRepositorioDisponibilidadeBanco repositorio,
        IRegistroEventos registroEventos,
        IConfiguration configuracao)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
        ArgumentNullException.ThrowIfNull(configuracao);

        var segundos = configuracao.GetValue<int?>("VerificacoesSaude:TempoLimiteSegundos") ?? 3;
        if (segundos is < 1 or > 10)
        {
            throw new InvalidOperationException("VerificacoesSaude:TempoLimiteSegundos deve estar entre 1 e 10.");
        }

        _tempoLimite = TimeSpan.FromSeconds(segundos);
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext contexto,
        CancellationToken tokenCancelamento = default)
    {
        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(tokenCancelamento);
        cancelamento.CancelAfter(_tempoLimite);

        try
        {
            var disponivel = await _repositorio.BancoEEsquemaDisponiveis(cancelamento.Token);
            return disponivel
                ? HealthCheckResult.Healthy("Banco e schema disponíveis.")
                : HealthCheckResult.Unhealthy("Banco ou schema indisponível.");
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException excecao)
        {
            _registroEventos.RegistrarAviso(
                nameof(VerificacaoProntidaoBanco),
                nameof(CheckHealthAsync),
                "A verificação de prontidão do banco excedeu o tempo limite.");
            return HealthCheckResult.Unhealthy("Banco ou schema indisponível.", excecao);
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(VerificacaoProntidaoBanco),
                nameof(CheckHealthAsync),
                "Não foi possível verificar o banco e o schema para readiness.",
                excecao);
            return HealthCheckResult.Unhealthy("Banco ou schema indisponível.", excecao);
        }
    }
}
