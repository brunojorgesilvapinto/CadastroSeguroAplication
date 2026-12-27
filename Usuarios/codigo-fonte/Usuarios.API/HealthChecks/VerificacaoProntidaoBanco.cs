using Microsoft.Extensions.Diagnostics.HealthChecks;
using Usuarios.Aplicacao.Contratos;

namespace Usuarios.API.HealthChecks;

/// <summary>Verifica a prontidão da API sem executar migrations.</summary>
public sealed class VerificacaoProntidaoBanco : IHealthCheck
{
    private readonly IRepositorioDisponibilidadeBanco _repositorio;
    private readonly IRegistroEventos _registroEventos;
    private readonly TimeSpan _tempoLimite;

    /// <summary>Cria a verificação de prontidão dependente do banco e do esquema.</summary>
    /// <param name="repositorio">Repositório que verifica conectividade e compatibilidade do esquema.</param>
    /// <param name="registroEventos">Adaptador de registro de falhas operacionais.</param>
    /// <param name="configuracao">Configuração externa de timeout da verificação.</param>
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

    /// <summary>Retorna prontidão saudável somente quando banco e esquema podem atender a API.</summary>
    /// <param name="contexto">Contexto da verificação de saúde.</param>
    /// <param name="tokenCancelamento">Token para cancelar a verificação.</param>
    /// <returns>Estado saudável ou indisponível sem expor detalhes internos.</returns>
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext contexto,
        CancellationToken tokenCancelamento = default)
    {
        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(tokenCancelamento);
        cancelamento.CancelAfter(_tempoLimite);

        try
        {
            var disponivel = await _repositorio.BancoEEsquemaDisponiveisAsync(cancelamento.Token);
            return disponivel
                ? HealthCheckResult.Healthy("Banco e esquema disponíveis.")
                : HealthCheckResult.Unhealthy("Banco ou esquema indisponível.");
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
            return HealthCheckResult.Unhealthy("Banco ou esquema indisponível.", excecao);
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(VerificacaoProntidaoBanco),
                nameof(CheckHealthAsync),
                "Não foi possível verificar o banco e o esquema para prontidão.",
                excecao);
            return HealthCheckResult.Unhealthy("Banco ou esquema indisponível.", excecao);
        }
    }
}
