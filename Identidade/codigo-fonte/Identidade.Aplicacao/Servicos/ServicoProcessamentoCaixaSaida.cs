using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;

namespace Identidade.Aplicacao.Servicos;

public sealed class ServicoProcessamentoCaixaSaida : IServicoProcessamentoCaixaSaida
{
    private static readonly TimeSpan DuracaoRetencaoSegredo = TimeSpan.FromHours(24);

    private readonly IRepositorioProcessamentoCaixaSaida _repositorio;
    private readonly IIntegracaoHttpUsuarios _integracaoUsuarios;
    private readonly IRegistroEventos _registroEventos;
    private readonly OpcoesCaixaSaida _opcoes;
    private readonly TimeProvider _relogio;
    private readonly Random _aleatorio;

    public ServicoProcessamentoCaixaSaida(
        IRepositorioProcessamentoCaixaSaida repositorio,
        IIntegracaoHttpUsuarios integracaoUsuarios,
        IRegistroEventos registroEventos,
        OpcoesCaixaSaida opcoes,
        TimeProvider relogio,
        Random aleatorio)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _integracaoUsuarios = integracaoUsuarios ?? throw new ArgumentNullException(nameof(integracaoUsuarios));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
        _opcoes = opcoes ?? throw new ArgumentNullException(nameof(opcoes));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _aleatorio = aleatorio ?? throw new ArgumentNullException(nameof(aleatorio));
        _opcoes.Validar();
    }

    public async Task<Resultado<SituacaoCadastro>> ProcessarOperacaoSincrona(
        Guid identificadorOperacao,
        CancellationToken tokenCancelamento)
    {
        try
        {
            for (var numeroTentativa = 0; numeroTentativa < _opcoes.TentativasSincronas; numeroTentativa++)
            {
                var tentativa = await ProcessarUmaTentativa(identificadorOperacao, tokenCancelamento);
                if (tentativa.Resultado.Sucesso || !tentativa.EventoReivindicado)
                {
                    return tentativa.Resultado;
                }

                var erro = tentativa.Resultado.Erros.Single();
                if (erro.Categoria != CategoriaErroAplicacao.FalhaTransitoria)
                {
                    return tentativa.Resultado;
                }

                if (numeroTentativa + 1 >= _opcoes.TentativasSincronas)
                {
                    return ResultadoSituacao(SituacaoCadastro.Pendente);
                }

                var agora = _relogio.GetUtcNow();
                var intervalo = erro.TentarNovamenteEmUtc is { } tentarNovamente
                    ? tentarNovamente - agora
                    : TimeSpan.Zero;
                if (intervalo < TimeSpan.Zero)
                {
                    intervalo = TimeSpan.Zero;
                }

                if (intervalo > TimeSpan.FromSeconds(_opcoes.IntervaloInicialSegundos))
                {
                    return ResultadoSituacao(SituacaoCadastro.Pendente);
                }

                await Task.Delay(intervalo, _relogio, tokenCancelamento);
            }

            return ResultadoSituacao(SituacaoCadastro.Pendente);
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoProcessamentoCaixaSaida),
                nameof(ProcessarOperacaoSincrona),
                "Não foi possível processar sincronamente o evento da caixa de saída.",
                excecao);
            return Resultado<SituacaoCadastro>.CriarFalha(CriarErroInterno());
        }
    }

    public async Task<Resultado<int>> ProcessarPendentes(CancellationToken tokenCancelamento)
    {
        try
        {
            var agora = _relogio.GetUtcNow();
            await _repositorio.RemoverSegredosConsultaExpirados(
                agora.Subtract(DuracaoRetencaoSegredo).UtcDateTime,
                _opcoes.MaximoEventosPorCiclo,
                tokenCancelamento);

            var operacoesElegiveis = await _repositorio.ObterOperacoesElegiveis(
                agora.UtcDateTime,
                _opcoes.MaximoEventosPorCiclo,
                tokenCancelamento);

            var quantidadeProcessada = 0;
            ErroAplicacao? erroInterno = null;
            foreach (var identificadorOperacao in operacoesElegiveis)
            {
                tokenCancelamento.ThrowIfCancellationRequested();
                try
                {
                    var tentativa = await ProcessarUmaTentativa(identificadorOperacao, tokenCancelamento);
                    if (tentativa.EventoReivindicado)
                    {
                        quantidadeProcessada++;
                    }

                    if (!tentativa.Resultado.Sucesso
                        && tentativa.Resultado.Erros.Any(erro => erro.Categoria == CategoriaErroAplicacao.Interna))
                    {
                        erroInterno ??= tentativa.Resultado.Erros[0];
                    }
                }
                catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception excecao)
                {
                    _registroEventos.RegistrarErro(
                        nameof(ServicoProcessamentoCaixaSaida),
                        nameof(ProcessarPendentes),
                        "O processamento de um evento da caixa de saída falhou; a concessão será recuperada após expirar.",
                        excecao);
                    erroInterno ??= CriarErroInterno();
                }
            }

            return erroInterno is null
                ? Resultado<int>.CriarSucesso(quantidadeProcessada)
                : Resultado<int>.CriarFalha(erroInterno);
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoProcessamentoCaixaSaida),
                nameof(ProcessarPendentes),
                "Não foi possível consultar ou processar a caixa de saída.",
                excecao);
            return Resultado<int>.CriarFalha(CriarErroInterno());
        }
    }

    private async Task<TentativaCaixaSaida> ProcessarUmaTentativa(
        Guid identificadorOperacao,
        CancellationToken tokenCancelamento)
    {
        var agora = _relogio.GetUtcNow();
        var identificadorConcessao = Guid.NewGuid().ToString("N");
        var quantidadeTentativas = await _repositorio.TentarReivindicar(
            identificadorOperacao,
            identificadorConcessao,
            agora.UtcDateTime,
            _opcoes.DuracaoConcessaoSegundos,
            tokenCancelamento);

        if (quantidadeTentativas is null)
        {
            return new TentativaCaixaSaida(
                false,
                await ObterSituacaoAtual(identificadorOperacao, tokenCancelamento));
        }

        var solicitacao = await _repositorio.ObterSolicitacaoReivindicada(
            identificadorOperacao,
            identificadorConcessao,
            _relogio.GetUtcNow().UtcDateTime,
            tokenCancelamento);
        if (solicitacao is null)
        {
            return new TentativaCaixaSaida(
                true,
                await ObterSituacaoAtual(identificadorOperacao, tokenCancelamento));
        }

        using var cancelamentoRenovacao = CancellationTokenSource.CreateLinkedTokenSource(tokenCancelamento);
        var tarefaRenovacao = ManterConcessao(
            identificadorOperacao,
            identificadorConcessao,
            cancelamentoRenovacao.Token);

        Resultado<bool> resposta;
        try
        {
            resposta = await _integracaoUsuarios.CriarPerfil(solicitacao, tokenCancelamento);
        }
        catch
        {
            cancelamentoRenovacao.Cancel();
            await tarefaRenovacao;
            throw;
        }

        cancelamentoRenovacao.Cancel();
        if (!await tarefaRenovacao)
        {
            return new TentativaCaixaSaida(
                true,
                await ObterSituacaoAtual(identificadorOperacao, tokenCancelamento));
        }

        agora = _relogio.GetUtcNow();
        if (resposta.Sucesso && resposta.Valor == true)
        {
            var concluido = await _repositorio.ConcluirAtomico(
                identificadorOperacao,
                identificadorConcessao,
                agora.UtcDateTime,
                tokenCancelamento);
            return new TentativaCaixaSaida(
                true,
                concluido
                    ? ResultadoSituacao(SituacaoCadastro.Ativo)
                    : await ObterSituacaoAtual(identificadorOperacao, tokenCancelamento));
        }

        var erro = resposta.Erros.Single();
        if (erro.Categoria is CategoriaErroAplicacao.FalhaPermanente
            or CategoriaErroAplicacao.Validacao
            or CategoriaErroAplicacao.Conflito)
        {
            var revisaoIniciada = await _repositorio.EncaminharParaRevisaoAtomico(
                identificadorOperacao,
                identificadorConcessao,
                agora.UtcDateTime,
                tokenCancelamento);
            return new TentativaCaixaSaida(
                true,
                revisaoIniciada
                    ? ResultadoSituacao(SituacaoCadastro.RevisaoNecessaria)
                    : await ObterSituacaoAtual(identificadorOperacao, tokenCancelamento));
        }

        var proximaTentativa = CalcularProximaTentativa(agora, quantidadeTentativas.Value, erro);
        var reagendada = await _repositorio.AgendarNovaTentativa(
            identificadorOperacao,
            identificadorConcessao,
            agora.UtcDateTime,
            proximaTentativa.UtcDateTime,
            tokenCancelamento);

        if (!reagendada)
        {
            return new TentativaCaixaSaida(
                true,
                await ObterSituacaoAtual(identificadorOperacao, tokenCancelamento));
        }

        var erroTransitorio = new ErroAplicacao(
            CategoriaErroAplicacao.FalhaTransitoria,
            erro.Codigo,
            erro.Mensagem,
            proximaTentativa);
        return new TentativaCaixaSaida(
            true,
            Resultado<SituacaoCadastro>.CriarFalha(erroTransitorio));
    }

    private async Task<bool> ManterConcessao(
        Guid identificadorOperacao,
        string identificadorConcessao,
        CancellationToken tokenCancelamento)
    {
        try
        {
            using var temporizador = new PeriodicTimer(
                TimeSpan.FromSeconds(_opcoes.IntervaloRenovacaoConcessaoSegundos),
                _relogio);

            while (await temporizador.WaitForNextTickAsync(tokenCancelamento))
            {
                var renovada = await _repositorio.RenovarConcessao(
                    identificadorOperacao,
                    identificadorConcessao,
                    _relogio.GetUtcNow().UtcDateTime,
                    _opcoes.DuracaoConcessaoSegundos,
                    tokenCancelamento);
                if (!renovada)
                {
                    return false;
                }
            }

            return true;
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            return true;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoProcessamentoCaixaSaida),
                nameof(ManterConcessao),
                "Não foi possível renovar a concessão do evento da caixa de saída.",
                excecao);
            return false;
        }
    }

    private DateTimeOffset CalcularProximaTentativa(
        DateTimeOffset agora,
        int quantidadeTentativas,
        ErroAplicacao erro)
    {
        var atrasoMaximo = TimeSpan.FromMinutes(_opcoes.IntervaloMaximoMinutos);
        var atrasoBase = TimeSpan.FromSeconds(_opcoes.IntervaloInicialSegundos);
        for (var indice = 1; indice < quantidadeTentativas && atrasoBase < atrasoMaximo; indice++)
        {
            var atrasoCalculadoTicks = atrasoBase.Ticks * _opcoes.FatorCrescimento;
            atrasoBase = TimeSpan.FromTicks((long)Math.Min(atrasoCalculadoTicks, atrasoMaximo.Ticks));
        }

        var atraso = _opcoes.JitterHabilitado
            ? TimeSpan.FromTicks((long)(atrasoBase.Ticks * _aleatorio.NextDouble()))
            : atrasoBase;

        if (erro.TentarNovamenteEmUtc is { } tentarNovamente)
        {
            var atrasoRetryAfter = tentarNovamente - agora;
            if (atrasoRetryAfter > atraso)
            {
                atraso = atrasoRetryAfter > atrasoMaximo ? atrasoMaximo : atrasoRetryAfter;
            }
        }

        return agora.Add(atraso);
    }

    private async Task<Resultado<SituacaoCadastro>> ObterSituacaoAtual(
        Guid identificadorOperacao,
        CancellationToken tokenCancelamento)
    {
        var situacao = await _repositorio.ObterSituacaoPorOperacao(identificadorOperacao, tokenCancelamento);
        return situacao is { } valor
            ? ResultadoSituacao(valor)
            : Resultado<SituacaoCadastro>.CriarFalha(CriarErroInterno());
    }

    private static Resultado<SituacaoCadastro> ResultadoSituacao(SituacaoCadastro situacao) =>
        Resultado<SituacaoCadastro>.CriarSucesso(situacao);

    private static ErroAplicacao CriarErroInterno() => new(
        CategoriaErroAplicacao.Interna,
        "FalhaProcessamentoCaixaSaida",
        "Não foi possível processar a caixa de saída.");

    private sealed record TentativaCaixaSaida(
        bool EventoReivindicado,
        Resultado<SituacaoCadastro> Resultado);
}
