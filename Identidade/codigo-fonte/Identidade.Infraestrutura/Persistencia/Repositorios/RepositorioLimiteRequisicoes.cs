using System.Data;
using Identidade.Aplicacao.Contratos;
using Identidade.Infraestrutura.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Identidade.Infraestrutura.Persistencia.Repositorios;

public sealed class RepositorioLimiteRequisicoes : IRepositorioLimiteRequisicoes
{
    private const long FrequenciaLimpeza = 100;
    private const int LimiteLimpezaPorLote = 250;
    private static long _solicitacoesAteLimpeza;

    private readonly ContextoIdentidade _contexto;

    public RepositorioLimiteRequisicoes(ContextoIdentidade contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
    }

    public async Task<DateTimeOffset?> TentarConsumir(
        string identificadorParticao,
        DateTime inicioJanelaUtc,
        DateTime fimJanelaUtc,
        int limite,
        CancellationToken tokenCancelamento)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identificadorParticao);
        if (identificadorParticao.Length != 64)
        {
            throw new ArgumentException("O identificador da partição deve ser um resumo SHA-256 hexadecimal.", nameof(identificadorParticao));
        }

        if (limite < 1 || fimJanelaUtc <= inicioJanelaUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(limite), "Os parâmetros da janela de limitação são inválidos.");
        }

        inicioJanelaUtc = DateTime.SpecifyKind(inicioJanelaUtc, DateTimeKind.Utc);
        fimJanelaUtc = DateTime.SpecifyKind(fimJanelaUtc, DateTimeKind.Utc);
        var expiraEmUtc = fimJanelaUtc.AddDays(1);

        // A contagem local apenas espaça a limpeza; a decisão de quota é compartilhada no MySQL.
        if (Interlocked.Increment(ref _solicitacoesAteLimpeza) % FrequenciaLimpeza == 0)
        {
            await _contexto.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM `ContadoresLimiteRequisicoes` WHERE `ExpiraEmUtc` <= {inicioJanelaUtc} LIMIT {LimiteLimpezaPorLote}",
                tokenCancelamento);
        }

        // A criação autocommit antecede o SELECT FOR UPDATE para serializar first-use sem deadlock entre INSERT IGNORE concorrentes.
        await _contexto.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT IGNORE INTO `ContadoresLimiteRequisicoes` (`IdentificadorParticao`, `InicioJanelaUtc`, `FimJanelaUtc`, `ExpiraEmUtc`, `Quantidade`) VALUES ({identificadorParticao}, {inicioJanelaUtc}, {fimJanelaUtc}, {expiraEmUtc}, 0)",
            tokenCancelamento);

        await using var transacao = await _contexto.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            tokenCancelamento);
        try
        {
            var contador = await _contexto.ContadoresLimiteRequisicoes
                .FromSqlInterpolated($"SELECT * FROM `ContadoresLimiteRequisicoes` WHERE `IdentificadorParticao` = {identificadorParticao} FOR UPDATE")
                .SingleAsync(tokenCancelamento);

            if (contador.InicioJanelaUtc != inicioJanelaUtc)
            {
                contador.IniciarJanela(inicioJanelaUtc, fimJanelaUtc);
            }

            if (contador.Quantidade >= limite)
            {
                await transacao.RollbackAsync(CancellationToken.None);
                _contexto.ChangeTracker.Clear();
                return new DateTimeOffset(fimJanelaUtc, TimeSpan.Zero);
            }

            contador.RegistrarConsumo();
            await _contexto.SaveChangesAsync(tokenCancelamento);
            await transacao.CommitAsync(tokenCancelamento);
            _contexto.ChangeTracker.Clear();
            return null;
        }
        catch
        {
            await transacao.RollbackAsync(CancellationToken.None);
            _contexto.ChangeTracker.Clear();
            throw;
        }
    }
}
