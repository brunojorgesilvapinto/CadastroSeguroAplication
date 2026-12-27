using System.Net;
using Gateway.API.Configuracao;
using Gateway.API.HealthChecks;
using Gateway.API.Middleware;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var construtor = WebApplication.CreateBuilder(args);

ValidadorConfiguracaoGateway.Validar(construtor.Configuration, construtor.Environment);

var proxiesConfiaveis = construtor.Configuration
    .GetSection("Proxies:EnderecosConfiaveis")
    .Get<string[]>() ?? [];

construtor.Services.Configure<ForwardedHeadersOptions>(opcoes =>
{
    opcoes.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    opcoes.ForwardLimit = 1;
    opcoes.RequireHeaderSymmetry = true;
    opcoes.KnownProxies.Clear();
    opcoes.KnownIPNetworks.Clear();

    foreach (var valor in proxiesConfiaveis)
    {
        if (IPAddress.TryParse(valor, out var endereco))
        {
            opcoes.KnownProxies.Add(endereco);
        }
        else if (System.Net.IPNetwork.TryParse(valor, out var rede))
        {
            opcoes.KnownIPNetworks.Add(rede);
        }
        else
        {
            throw new InvalidOperationException(
                "Proxies:EnderecosConfiaveis deve conter endereços IP ou redes CIDR válidos.");
        }
    }
});

construtor.Services.AddProblemDetails();
construtor.Services.AddAuthorization();
construtor.Services.AddHealthChecks()
    .AddCheck("Processo", () => HealthCheckResult.Healthy(), tags: ["vitalidade"])
    .AddCheck<VerificacaoConfiguracaoProxy>("ConfiguracaoProxy", tags: ["prontidao"]);
construtor.Services.AddReverseProxy()
    .LoadFromConfig(construtor.Configuration.GetSection("ReverseProxy"));

var aplicacao = construtor.Build();

aplicacao.UseMiddleware<MiddlewareRegistroRequisicoes>();
aplicacao.UseExceptionHandler();
if (proxiesConfiaveis.Length > 0)
{
    aplicacao.UseForwardedHeaders();
}
aplicacao.UseAuthorization();
aplicacao.MapHealthChecks("/health/live", CriarOpcoesHealthCheck("vitalidade"));
aplicacao.MapHealthChecks("/health/ready", CriarOpcoesHealthCheck("prontidao"));
aplicacao.MapReverseProxy();
aplicacao.Run();

static HealthCheckOptions CriarOpcoesHealthCheck(string etiqueta) => new()
{
    Predicate = verificacao => verificacao.Tags.Contains(etiqueta),
    ResponseWriter = async (contexto, relatorio) =>
    {
        contexto.Response.ContentType = "application/json";
        var estado = relatorio.Status == HealthStatus.Healthy ? "Saudavel" : "Indisponivel";
        await System.Text.Json.JsonSerializer.SerializeAsync(
            contexto.Response.Body,
            new { estado },
            cancellationToken: contexto.RequestAborted);
    }
};

public partial class Program
{
}
