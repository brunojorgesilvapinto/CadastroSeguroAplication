using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Identidade.API;

public sealed class ProcessadorCaixaSaidaEmSegundoPlano(
    IServiceScopeFactory criadorEscopo,
    OpcoesCaixaSaida opcoes,
    TimeProvider relogio,
    IRegistroEventos registroEventos) : BackgroundService
{
    private readonly IServiceScopeFactory _criadorEscopo = criadorEscopo
        ?? throw new ArgumentNullException(nameof(criadorEscopo));
    private readonly OpcoesCaixaSaida _opcoes = opcoes
        ?? throw new ArgumentNullException(nameof(opcoes));
    private readonly TimeProvider _relogio = relogio
        ?? throw new ArgumentNullException(nameof(relogio));
    private readonly IRegistroEventos _registroEventos = registroEventos
        ?? throw new ArgumentNullException(nameof(registroEventos));

    protected override async Task ExecuteAsync(CancellationToken tokenCancelamento)
    {
        using var temporizador = new PeriodicTimer(
            TimeSpan.FromSeconds(_opcoes.IntervaloConsultaSegundos),
            _relogio);

        try
        {
            while (await temporizador.WaitForNextTickAsync(tokenCancelamento))
            {
                try
                {
                    await using var escopo = _criadorEscopo.CreateAsyncScope();
                    var servico = escopo.ServiceProvider.GetRequiredService<IServicoProcessamentoCaixaSaida>();
                    var resultado = await servico.ProcessarPendentes(tokenCancelamento);
                    if (!resultado.Sucesso)
                    {
                        foreach (var erro in resultado.Erros)
                        {
                            _registroEventos.RegistrarAviso(
                                nameof(ProcessadorCaixaSaidaEmSegundoPlano),
                                nameof(ExecuteAsync),
                                $"O ciclo da caixa de saída terminou com falha: {erro.Codigo}.");
                        }
                    }
                }
                catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception excecao)
                {
                    _registroEventos.RegistrarErro(
                        nameof(ProcessadorCaixaSaidaEmSegundoPlano),
                        nameof(ExecuteAsync),
                        "O ciclo da caixa de saída falhou; uma nova tentativa ocorrerá no próximo intervalo.",
                        excecao);
                }
            }
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
        }
    }
}
