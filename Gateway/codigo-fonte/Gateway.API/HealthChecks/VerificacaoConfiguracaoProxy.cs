using Microsoft.Extensions.Diagnostics.HealthChecks;
using Gateway.API.Configuracao;
using Yarp.ReverseProxy.Configuration;

namespace Gateway.API.HealthChecks;

internal sealed class VerificacaoConfiguracaoProxy : IHealthCheck
{
    private readonly IProxyConfigProvider _provedorConfiguracao;

    public VerificacaoConfiguracaoProxy(IProxyConfigProvider provedorConfiguracao)
    {
        _provedorConfiguracao = provedorConfiguracao
            ?? throw new ArgumentNullException(nameof(provedorConfiguracao));
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext contexto,
        CancellationToken tokenCancelamento = default)
    {
        tokenCancelamento.ThrowIfCancellationRequested();

        var configuracao = _provedorConfiguracao.GetConfig();
        var rotas = configuracao.Routes.Select(rota => rota.RouteId).ToHashSet(StringComparer.Ordinal);
        var clusters = configuracao.Clusters.ToDictionary(cluster => cluster.ClusterId, StringComparer.Ordinal);

        var rotaInvalida = configuracao.Routes.Any(rota =>
        {
            if (!RotasGateway.ExternasAprovadas.TryGetValue(rota.RouteId, out var esperada))
            {
                return true;
            }

            var metodos = rota.Match?.Methods;
            return !string.Equals(rota.ClusterId, RotasGateway.ClusterIdentidade, StringComparison.Ordinal)
                || !string.Equals(rota.AuthorizationPolicy, "Anonymous", StringComparison.Ordinal)
                || !string.Equals(rota.Match?.Path, esperada.Caminho, StringComparison.Ordinal)
                || metodos is null
                || metodos.Count != 1
                || !string.Equals(metodos[0], esperada.Metodo, StringComparison.OrdinalIgnoreCase);
        });
        if (!clusters.TryGetValue(RotasGateway.ClusterIdentidade, out var cluster) || cluster is null)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Configuração local do proxy indisponível."));
        }

        var destinos = cluster.Destinations;
        if (destinos is null || destinos.Count != 1)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Configuração local do proxy indisponível."));
        }

        var clusterInvalido = destinos.Any(destino =>
                !Uri.TryCreate(destino.Value.Address, UriKind.Absolute, out var endereco)
                || endereco.Scheme is not ("http" or "https")
                || !string.IsNullOrEmpty(endereco.UserInfo));

        if (rotas.Count != RotasGateway.ExternasAprovadas.Count
            || !rotas.SetEquals(RotasGateway.ExternasAprovadas.Keys)
            || rotaInvalida
            || clusterInvalido)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Configuração local do proxy indisponível."));
        }

        return Task.FromResult(HealthCheckResult.Healthy());
    }
}
