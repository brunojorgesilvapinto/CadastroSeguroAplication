using System.Text.Json.Serialization;
using Identidade.API;
using Identidade.API.Configuracao;
using Identidade.API.HealthChecks;
using Identidade.API.Middleware;
using Identidade.Aplicacao.Contratos;
using Identidade.Infraestrutura;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Net;

var construtor = WebApplication.CreateBuilder(args);

ValidarHostsPermitidos(
    construtor.Configuration["AllowedHosts"],
    construtor.Environment);

construtor.Services.AddControllers()
    .AddJsonOptions(opcoes =>
        opcoes.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
construtor.Services.AdicionarAutenticacaoTokenAcesso(construtor.Configuration);
construtor.Services.AddAuthorization();
construtor.Services.AddOpenApi();
construtor.Services.AddProblemDetails();
construtor.Services.AddHealthChecks()
    .AddCheck(
        "Processo",
        () => HealthCheckResult.Healthy(),
        tags: ["liveness"])
    .AddCheck<VerificacaoProntidaoBanco>("BancoESchema", tags: ["readiness"]);

var origensPermitidas = construtor.Configuration
    .GetSection("Cors:OrigensPermitidas")
    .Get<string[]>() ?? [];
var proxiesConfiaveis = construtor.Configuration
    .GetSection("Proxies:EnderecosConfiaveis")
    .Get<string[]>() ?? [];

construtor.Services.AddCors(opcoes =>
    opcoes.AddPolicy("OrigensConfiguradas", politica =>
        politica.WithOrigins(origensPermitidas)
            .AllowAnyHeader()
            .AllowAnyMethod()));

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
            throw new InvalidOperationException("Proxies:EnderecosConfiaveis deve conter endereços IP ou redes CIDR válidos.");
        }
    }
});

var conexaoIdentidade = construtor.Configuration.GetConnectionString("Identidade")
    ?? throw new InvalidOperationException("A configuração ConnectionStrings:Identidade é obrigatória.");

construtor.Services.AdicionarServicosAplicacao(construtor.Configuration);
construtor.Services.AdicionarInfraestruturaIdentidade(
    conexaoIdentidade,
    construtor.Configuration,
    construtor.Environment);
construtor.Services.AddHostedService<ProcessadorCaixaSaidaEmSegundoPlano>();

var aplicacao = construtor.Build();

aplicacao.UseExceptionHandler();
aplicacao.UseStatusCodePages();
if (proxiesConfiaveis.Length > 0)
{
    aplicacao.UseForwardedHeaders();
}
aplicacao.UseHttpsRedirection();
aplicacao.UseRouting();
aplicacao.UseCors("OrigensConfiguradas");
aplicacao.UseMiddleware<LimitadorRequisicoesDistribuido>();
aplicacao.UseAuthentication();
aplicacao.UseAuthorization();

if (aplicacao.Environment.IsDevelopment())
{
    aplicacao.MapOpenApi();
}

aplicacao.MapControllers();
aplicacao.MapHealthChecks("/health/live", CriarOpcoesHealthCheck("liveness"));
aplicacao.MapHealthChecks("/health/ready", CriarOpcoesHealthCheck("readiness"));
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

static void ValidarHostsPermitidos(string? hostsConfigurados, IHostEnvironment ambiente)
{
    if (ambiente.IsDevelopment())
    {
        return;
    }

    var hosts = hostsConfigurados?.Split(
        ';',
        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
    if (hosts.Length == 0 || hosts.Any(host => host.Contains('*')))
    {
        throw new InvalidOperationException(
            "AllowedHosts deve enumerar hosts específicos e não pode usar wildcard fora de Development.");
    }
}

public partial class Program
{
}
