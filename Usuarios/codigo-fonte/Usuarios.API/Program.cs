using Usuarios.API.Configuracao;
using Usuarios.API.HealthChecks;
using Usuarios.API.Middleware;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Usuarios.Aplicacao.Contratos;
using Usuarios.Aplicacao.Servicos;
using Usuarios.Infraestrutura;
using Usuarios.Infraestrutura.Seguranca;

var construtor = WebApplication.CreateBuilder(args);
var opcoesAutenticacao = ConfiguracaoAutenticacaoServico.CarregarOpcoes(construtor.Configuration, construtor.Environment);
var cadeiaConexao = construtor.Configuration.GetConnectionString("Usuarios");
if (string.IsNullOrWhiteSpace(cadeiaConexao))
{
    throw new InvalidOperationException("A configuração ConnectionStrings:Usuarios é obrigatória.");
}

ValidarHostsPermitidos(construtor.Configuration, construtor.Environment);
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

construtor.Services.AddControllers()
    .AddJsonOptions(opcoes =>
    {
        opcoes.JsonSerializerOptions.PropertyNameCaseInsensitive = false;
        opcoes.JsonSerializerOptions.UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow;
        opcoes.JsonSerializerOptions.AllowDuplicateProperties = false;
        opcoes.JsonSerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict;
        opcoes.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    });
construtor.Services.AddOpenApi();
construtor.Services.AddHealthChecks()
    .AddCheck("Processo", () => HealthCheckResult.Healthy(), tags: ["vitalidade"])
    .AddCheck<VerificacaoProntidaoBanco>("BancoESquema", tags: ["prontidao"]);
construtor.Services.AddProblemDetails();
construtor.Services.AdicionarAutenticacaoServico(opcoesAutenticacao);
construtor.Services.AdicionarInfraestruturaUsuarios(
    cadeiaConexao,
    new OpcoesConsultaChavesPublicas(
        opcoesAutenticacao.EnderecoJwks,
        opcoesAutenticacao.TempoLimiteJwksSegundos,
        opcoesAutenticacao.RetryAfterSegundos));
construtor.Services.AddScoped<IServicoCriacaoPerfil, ServicoCriacaoPerfil>();

var aplicacao = construtor.Build();
aplicacao.UseExceptionHandler();
aplicacao.UseMiddleware<MiddlewareCorrelacaoMetricas>();
aplicacao.UseStatusCodePages();
if (proxiesConfiaveis.Length > 0)
{
    aplicacao.UseForwardedHeaders();
}

aplicacao.UseHttpsRedirection();
aplicacao.UseRouting();
aplicacao.UseAuthentication();
aplicacao.UseAuthorization();
if (aplicacao.Environment.IsDevelopment())
{
    aplicacao.MapOpenApi();
}

aplicacao.MapControllers();
aplicacao.MapHealthChecks("/health/live", CriarOpcoesHealthCheck("vitalidade"));
aplicacao.MapHealthChecks("/health/ready", CriarOpcoesHealthCheck("prontidao"));
aplicacao.Run();

static void ValidarHostsPermitidos(IConfiguration configuracao, IHostEnvironment ambiente)
{
    if (ambiente.IsDevelopment())
    {
        return;
    }

    var hostsPermitidos = configuracao["AllowedHosts"];
    if (string.IsNullOrWhiteSpace(hostsPermitidos)
        || hostsPermitidos.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Any(host => host is "*" or "+"))
    {
        throw new InvalidOperationException("AllowedHosts deve enumerar hosts específicos fora de Development.");
    }
}

static HealthCheckOptions CriarOpcoesHealthCheck(string etiqueta) => new()
{
    Predicate = verificacao => verificacao.Tags.Contains(etiqueta),
    ResponseWriter = async (contexto, relatorio) =>
    {
        contexto.Response.ContentType = "application/json";
        var estado = relatorio.Status == HealthStatus.Healthy ? "Saudavel" : "Indisponivel";
        await JsonSerializer.SerializeAsync(
            contexto.Response.Body,
            new { estado },
            cancellationToken: contexto.RequestAborted);
    }
};

/// <summary>Tipo de entrada da API usado pelo ambiente de testes do ASP.NET Core.</summary>
public partial class Program { }
