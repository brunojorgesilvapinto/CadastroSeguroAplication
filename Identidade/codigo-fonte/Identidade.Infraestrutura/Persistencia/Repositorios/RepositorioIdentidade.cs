using System.Data;
using System.Security.Cryptography;
using System.Text;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;
using Identidade.Infraestrutura.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Identidade.Infraestrutura.Persistencia.Repositorios;

public sealed class RepositorioIdentidade :
    IRepositorioIdentidade,
    IRepositorioCadastroIdentidade,
    IRepositorioProcessamentoCaixaSaida,
    IRepositorioDisponibilidadeBanco
{
    private readonly ContextoIdentidade _contexto;

    public RepositorioIdentidade(ContextoIdentidade contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
    }

    public Task<ContaIdentidade?> ObterPorIdentificador(Guid identificador, CancellationToken tokenCancelamento) =>
        _contexto.Identidades
            .AsNoTracking()
            .SingleOrDefaultAsync(identidade => identidade.Identificador == identificador, tokenCancelamento);

    public async Task<bool> BancoEEsquemaDisponiveis(CancellationToken tokenCancelamento)
    {
        if (!await _contexto.Database.CanConnectAsync(tokenCancelamento))
        {
            return false;
        }

        var migracoesPendentes = await _contexto.Database.GetPendingMigrationsAsync(tokenCancelamento);
        return !migracoesPendentes.Any();
    }

    public Task<ContaIdentidade?> ObterPorIdentificadorAcesso(
        string identificadorAcesso,
        CancellationToken tokenCancelamento)
    {
        var identificadorNormalizado = ContaIdentidade.NormalizarIdentificadorAcesso(identificadorAcesso);
        return _contexto.Identidades
            .AsNoTracking()
            .SingleOrDefaultAsync(
                identidade => identidade.IdentificadorAcesso == identificadorNormalizado,
                tokenCancelamento);
    }

    public async Task Salvar(ContaIdentidade identidade, CancellationToken tokenCancelamento)
    {
        ArgumentNullException.ThrowIfNull(identidade);

        var entrada = _contexto.Attach(identidade);
        entrada.Property(conta => conta.Situacao).IsModified = true;
        await _contexto.SaveChangesAsync(tokenCancelamento);
        _contexto.ChangeTracker.Clear();
    }

    public async Task<bool> AtualizarHashSenhaSeAtual(
        Guid identificadorIdentidade,
        string hashAnterior,
        string hashNovo,
        CancellationToken tokenCancelamento)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hashAnterior);
        ArgumentException.ThrowIfNullOrWhiteSpace(hashNovo);

        var quantidadeAtualizada = await _contexto.Identidades
            .Where(identidade => identidade.Identificador == identificadorIdentidade
                && identidade.HashSenha == hashAnterior)
            .ExecuteUpdateAsync(
                atualizacao => atualizacao.SetProperty(identidade => identidade.HashSenha, hashNovo),
                tokenCancelamento);

        return quantidadeAtualizada == 1;
    }

    public async Task<RegistroCadastroIdempotente?> ObterPorChaveIdempotencia(
        string chaveIdempotencia,
        CancellationToken tokenCancelamento)
    {
        var hashChave = CalcularHashChave(chaveIdempotencia);
        var reserva = await _contexto.ChavesIdempotenciaAtivas
            .AsNoTracking()
            .Include(chave => chave.Registro)
            .ThenInclude(registro => registro.Identidade)
            .SingleOrDefaultAsync(chave => chave.HashChave == hashChave, tokenCancelamento);

        if (reserva is null)
        {
            return null;
        }

        var registro = reserva.Registro;
        if (registro.ExpiraEmUtc <= DateTime.UtcNow && registro.Identidade.Situacao != SituacaoCadastro.Pendente)
        {
            return null;
        }

        return new RegistroCadastroIdempotente(
            registro.IdentificadorIdentidade,
            registro.Identidade.Situacao,
            registro.ImpressaoDigitalSolicitacao,
            registro.VersaoChaveImpressao,
            registro.VerificadorSegredoConsulta,
            registro.SegredoConsultaProtegido,
            registro.CriadoEmUtc,
            registro.ExpiraEmUtc);
    }

    public async Task<RegistroCadastroIdempotente?> ObterPorIdentificadorIdentidade(
        Guid identificadorIdentidade,
        CancellationToken tokenCancelamento)
    {
        var registro = await _contexto.RegistrosIdempotenciaCadastro
            .AsNoTracking()
            .Include(item => item.Identidade)
            .SingleOrDefaultAsync(
                item => item.IdentificadorIdentidade == identificadorIdentidade,
                tokenCancelamento);

        if (registro is null)
        {
            return null;
        }

        return new RegistroCadastroIdempotente(
            registro.IdentificadorIdentidade,
            registro.Identidade.Situacao,
            registro.ImpressaoDigitalSolicitacao,
            registro.VersaoChaveImpressao,
            registro.VerificadorSegredoConsulta,
            registro.SegredoConsultaProtegido,
            registro.CriadoEmUtc,
            registro.ExpiraEmUtc);
    }

    public Task<bool> ExisteCadastroQueDependeDaVersaoImpressao(
        string versaoChaveImpressao,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento) =>
        _contexto.RegistrosIdempotenciaCadastro
            .AsNoTracking()
            .Include(registro => registro.Identidade)
            .AnyAsync(
                registro => registro.VersaoChaveImpressao == versaoChaveImpressao
                    && (registro.ExpiraEmUtc > agoraUtc
                        || registro.Identidade.Situacao == SituacaoCadastro.Pendente),
                tokenCancelamento);

    public async Task<ResultadoPersistenciaCadastro> TentarSalvarCadastroPendenteAtomico(
        DadosCadastroPendente cadastro,
        CancellationToken tokenCancelamento)
    {
        ArgumentNullException.ThrowIfNull(cadastro);
        var hashChave = CalcularHashChave(cadastro.ChaveIdempotencia);

        await using var transacao = await _contexto.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            tokenCancelamento);
        try
        {
            var reservaExistente = await _contexto.ChavesIdempotenciaAtivas
                .Include(chave => chave.Registro)
                .ThenInclude(registro => registro.Identidade)
                .SingleOrDefaultAsync(chave => chave.HashChave == hashChave, tokenCancelamento);

            if (reservaExistente is not null)
            {
                var registroExistente = reservaExistente.Registro;
                var expiradoEFinalizado = registroExistente.ExpiraEmUtc <= DateTime.UtcNow
                    && registroExistente.Identidade.Situacao != SituacaoCadastro.Pendente;

                if (!expiradoEFinalizado)
                {
                    await transacao.RollbackAsync(CancellationToken.None);
                    _contexto.ChangeTracker.Clear();
                    return ResultadoPersistenciaCadastro.ChaveIdempotenciaEmUso;
                }

                // O histórico idempotente permanece; somente a reserva vencida é liberada para reutilização.
                _contexto.ChavesIdempotenciaAtivas.Remove(reservaExistente);
                await _contexto.SaveChangesAsync(tokenCancelamento);
            }

            var registro = new RegistroIdempotenciaCadastro(
                Guid.NewGuid(),
                cadastro.Identidade.Identificador,
                hashChave,
                cadastro.ImpressaoDigitalSolicitacao,
                cadastro.VersaoChaveImpressao,
                cadastro.VerificadorSegredoConsulta,
                cadastro.SegredoConsultaProtegido,
                cadastro.CriadoEmUtc,
                cadastro.ExpiraEmUtc);
            var chaveAtiva = new ChaveIdempotenciaAtiva(hashChave, registro.Identificador);
            var evento = new EventoCaixaSaida(
                cadastro.EventoCriacaoPerfil.IdentificadorOperacao,
                cadastro.Identidade.Identificador,
                cadastro.CriadoEmUtc);

            _contexto.Identidades.Add(cadastro.Identidade);
            _contexto.RegistrosIdempotenciaCadastro.Add(registro);
            _contexto.ChavesIdempotenciaAtivas.Add(chaveAtiva);
            _contexto.EventosCaixaSaida.Add(evento);

            await _contexto.SaveChangesAsync(tokenCancelamento);
            await transacao.CommitAsync(tokenCancelamento);
            _contexto.ChangeTracker.Clear();
            return ResultadoPersistenciaCadastro.Salvo;
        }
        catch (DbUpdateException)
        {
            await transacao.RollbackAsync(CancellationToken.None);
            _contexto.ChangeTracker.Clear();

            var chaveReservadaPorConcorrencia = await _contexto.ChavesIdempotenciaAtivas
                .AsNoTracking()
                .AnyAsync(chave => chave.HashChave == hashChave, tokenCancelamento);
            if (chaveReservadaPorConcorrencia)
            {
                return ResultadoPersistenciaCadastro.ChaveIdempotenciaEmUso;
            }

            var identidadeDuplicada = await ObterPorIdentificadorAcesso(
                cadastro.Identidade.IdentificadorAcesso,
                tokenCancelamento);
            if (identidadeDuplicada is not null)
            {
                return ResultadoPersistenciaCadastro.IdentificadorAcessoEmUso;
            }

            throw;
        }
        catch
        {
            await transacao.RollbackAsync(CancellationToken.None);
            _contexto.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<IReadOnlyList<Guid>> ObterOperacoesElegiveis(
        DateTime agoraUtc,
        int limite,
        CancellationToken tokenCancelamento)
    {
        if (limite < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limite), "O limite de eventos deve ser maior que zero.");
        }

        agoraUtc = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
        return await _contexto.EventosCaixaSaida
            .AsNoTracking()
            .Where(evento =>
                (evento.Situacao == SituacaoEventoCaixaSaida.Pendente
                    && evento.ProximaTentativaEmUtc <= agoraUtc)
                || (evento.Situacao == SituacaoEventoCaixaSaida.Processando
                    && evento.ConcessaoExpiraEmUtc <= agoraUtc))
            .OrderBy(evento => evento.ProximaTentativaEmUtc)
            .Select(evento => evento.IdentificadorOperacao)
            .Take(limite)
            .ToListAsync(tokenCancelamento);
    }

    public async Task<int?> TentarReivindicar(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        int duracaoConcessaoSegundos,
        CancellationToken tokenCancelamento)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identificadorConcessao);
        if (duracaoConcessaoSegundos < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(duracaoConcessaoSegundos),
                "A duração da concessão deve ser maior que zero.");
        }

        agoraUtc = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
        var linhasAfetadas = await _contexto.EventosCaixaSaida
            .Where(evento => evento.IdentificadorOperacao == identificadorOperacao
                && ((evento.Situacao == SituacaoEventoCaixaSaida.Pendente
                        && evento.ProximaTentativaEmUtc <= agoraUtc)
                    || (evento.Situacao == SituacaoEventoCaixaSaida.Processando
                        && evento.ConcessaoExpiraEmUtc <= agoraUtc)))
            .ExecuteUpdateAsync(atualizacao => atualizacao
                .SetProperty(evento => evento.Situacao, SituacaoEventoCaixaSaida.Processando)
                .SetProperty(evento => evento.IdentificadorConcessao, identificadorConcessao)
                .SetProperty(
                    evento => evento.ConcessaoExpiraEmUtc,
                    agoraUtc.AddSeconds(duracaoConcessaoSegundos))
                .SetProperty(evento => evento.QuantidadeTentativas, evento => evento.QuantidadeTentativas + 1),
                tokenCancelamento);

        if (linhasAfetadas != 1)
        {
            return null;
        }

        return await _contexto.EventosCaixaSaida
            .AsNoTracking()
            .Where(evento => evento.IdentificadorOperacao == identificadorOperacao
                && evento.IdentificadorConcessao == identificadorConcessao)
            .Select(evento => (int?)evento.QuantidadeTentativas)
            .SingleOrDefaultAsync(tokenCancelamento);
    }

    public Task<SolicitacaoCriacaoPerfil?> ObterSolicitacaoReivindicada(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento)
    {
        agoraUtc = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
        return _contexto.EventosCaixaSaida
            .AsNoTracking()
            .Where(evento => evento.IdentificadorOperacao == identificadorOperacao
                && evento.Situacao == SituacaoEventoCaixaSaida.Processando
                && evento.IdentificadorConcessao == identificadorConcessao
                && evento.ConcessaoExpiraEmUtc > agoraUtc)
            .Select(evento => new SolicitacaoCriacaoPerfil(
                evento.IdentificadorIdentidade,
                evento.IdentificadorOperacao))
            .SingleOrDefaultAsync(tokenCancelamento);
    }

    public async Task<bool> RenovarConcessao(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        int duracaoConcessaoSegundos,
        CancellationToken tokenCancelamento)
    {
        agoraUtc = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
        var linhasAfetadas = await _contexto.EventosCaixaSaida
            .Where(evento => evento.IdentificadorOperacao == identificadorOperacao
                && evento.Situacao == SituacaoEventoCaixaSaida.Processando
                && evento.IdentificadorConcessao == identificadorConcessao
                && evento.ConcessaoExpiraEmUtc > agoraUtc)
            .ExecuteUpdateAsync(atualizacao => atualizacao.SetProperty(
                evento => evento.ConcessaoExpiraEmUtc,
                agoraUtc.AddSeconds(duracaoConcessaoSegundos)), tokenCancelamento);

        return linhasAfetadas == 1;
    }

    public async Task<bool> AgendarNovaTentativa(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        DateTime proximaTentativaEmUtc,
        CancellationToken tokenCancelamento)
    {
        agoraUtc = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
        proximaTentativaEmUtc = DateTime.SpecifyKind(proximaTentativaEmUtc, DateTimeKind.Utc);
        var linhasAfetadas = await _contexto.EventosCaixaSaida
            .Where(evento => evento.IdentificadorOperacao == identificadorOperacao
                && evento.Situacao == SituacaoEventoCaixaSaida.Processando
                && evento.IdentificadorConcessao == identificadorConcessao
                && evento.ConcessaoExpiraEmUtc > agoraUtc)
            .ExecuteUpdateAsync(atualizacao => atualizacao
                .SetProperty(evento => evento.Situacao, SituacaoEventoCaixaSaida.Pendente)
                .SetProperty(evento => evento.ProximaTentativaEmUtc, proximaTentativaEmUtc)
                .SetProperty(evento => evento.IdentificadorConcessao, (string?)null)
                .SetProperty(evento => evento.ConcessaoExpiraEmUtc, (DateTime?)null),
                tokenCancelamento);

        return linhasAfetadas == 1;
    }

    public Task<bool> ConcluirAtomico(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento) =>
        FinalizarAtomico(
            identificadorOperacao,
            identificadorConcessao,
            agoraUtc,
            SituacaoEventoCaixaSaida.Concluido,
            tokenCancelamento);

    public Task<bool> EncaminharParaRevisaoAtomico(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento) =>
        FinalizarAtomico(
            identificadorOperacao,
            identificadorConcessao,
            agoraUtc,
            SituacaoEventoCaixaSaida.RevisaoNecessaria,
            tokenCancelamento);

    public Task<SituacaoCadastro?> ObterSituacaoPorOperacao(
        Guid identificadorOperacao,
        CancellationToken tokenCancelamento) =>
        _contexto.EventosCaixaSaida
            .AsNoTracking()
            .Where(evento => evento.IdentificadorOperacao == identificadorOperacao)
            .Select(evento => (SituacaoCadastro?)evento.Identidade.Situacao)
            .SingleOrDefaultAsync(tokenCancelamento);

    public async Task<int> RemoverSegredosConsultaExpirados(
        DateTime limiteUtc,
        int limite,
        CancellationToken tokenCancelamento)
    {
        limiteUtc = DateTime.SpecifyKind(limiteUtc, DateTimeKind.Utc);
        var identidadesFinalizadas = await _contexto.EventosCaixaSaida
            .AsNoTracking()
            .Where(evento => evento.FinalizadoEmUtc <= limiteUtc
                && evento.Situacao != SituacaoEventoCaixaSaida.Pendente
                && evento.Situacao != SituacaoEventoCaixaSaida.Processando)
            .OrderBy(evento => evento.FinalizadoEmUtc)
            .Select(evento => evento.IdentificadorIdentidade)
            .Take(limite)
            .ToListAsync(tokenCancelamento);

        if (identidadesFinalizadas.Count == 0)
        {
            return 0;
        }

        return await _contexto.RegistrosIdempotenciaCadastro
            .Where(registro => identidadesFinalizadas.Contains(registro.IdentificadorIdentidade)
                && registro.SegredoConsultaProtegido != null)
            .ExecuteUpdateAsync(atualizacao => atualizacao.SetProperty(
                registro => registro.SegredoConsultaProtegido,
                (string?)null), tokenCancelamento);
    }

    private async Task<bool> FinalizarAtomico(
        Guid identificadorOperacao,
        string identificadorConcessao,
        DateTime agoraUtc,
        SituacaoEventoCaixaSaida situacaoFinal,
        CancellationToken tokenCancelamento)
    {
        agoraUtc = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
        await using var transacao = await _contexto.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            tokenCancelamento);
        try
        {
            var eventosAfetados = await _contexto.EventosCaixaSaida
                .Where(evento => evento.IdentificadorOperacao == identificadorOperacao
                    && evento.Situacao == SituacaoEventoCaixaSaida.Processando
                    && evento.IdentificadorConcessao == identificadorConcessao
                    && evento.ConcessaoExpiraEmUtc > agoraUtc)
                .ExecuteUpdateAsync(atualizacao => atualizacao
                    .SetProperty(evento => evento.Situacao, situacaoFinal)
                    .SetProperty(evento => evento.FinalizadoEmUtc, agoraUtc)
                    .SetProperty(evento => evento.IdentificadorConcessao, (string?)null)
                    .SetProperty(evento => evento.ConcessaoExpiraEmUtc, (DateTime?)null),
                    tokenCancelamento);

            if (eventosAfetados != 1)
            {
                await transacao.RollbackAsync(CancellationToken.None);
                _contexto.ChangeTracker.Clear();
                return false;
            }

            var identificadorIdentidade = await _contexto.EventosCaixaSaida
                .AsNoTracking()
                .Where(evento => evento.IdentificadorOperacao == identificadorOperacao)
                .Select(evento => evento.IdentificadorIdentidade)
                .SingleAsync(tokenCancelamento);
            var identidade = await _contexto.Identidades
                .SingleOrDefaultAsync(item => item.Identificador == identificadorIdentidade
                    && item.Situacao == SituacaoCadastro.Pendente,
                    tokenCancelamento);

            if (identidade is null)
            {
                await transacao.RollbackAsync(CancellationToken.None);
                _contexto.ChangeTracker.Clear();
                return false;
            }

            if (situacaoFinal == SituacaoEventoCaixaSaida.Concluido)
            {
                identidade.Ativar();
            }
            else
            {
                identidade.MarcarParaRevisao();
            }

            await _contexto.SaveChangesAsync(tokenCancelamento);
            await transacao.CommitAsync(tokenCancelamento);
            _contexto.ChangeTracker.Clear();
            return true;
        }
        catch
        {
            await transacao.RollbackAsync(CancellationToken.None);
            _contexto.ChangeTracker.Clear();
            throw;
        }
    }

    private static string CalcularHashChave(string chaveIdempotencia)
    {
        if (string.IsNullOrWhiteSpace(chaveIdempotencia))
        {
            throw new ArgumentException("A chave de idempotência é obrigatória.", nameof(chaveIdempotencia));
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chaveIdempotencia)));
    }
}
