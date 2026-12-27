using System.Data;
using System.Security.Cryptography;
using System.Text;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;
using Microsoft.EntityFrameworkCore;

namespace Identidade.Infraestrutura.Persistencia.Repositorios;

public sealed class RepositorioTokensRenovacao : IRepositorioTokensRenovacao
{
    private readonly ContextoIdentidade _contexto;

    public RepositorioTokensRenovacao(ContextoIdentidade contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
    }

    public async Task<bool> CriarAtomico(
        Guid identificadorIdentidade,
        Guid identificadorFamilia,
        string tokenRenovacao,
        DateTime agoraUtc,
        DateTime expiraEmUtc,
        CancellationToken tokenCancelamento)
    {
        agoraUtc = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
        expiraEmUtc = DateTime.SpecifyKind(expiraEmUtc, DateTimeKind.Utc);

        await using var transacao = await _contexto.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            tokenCancelamento);
        try
        {
            var identidadeAtiva = await _contexto.Identidades
                .AnyAsync(identidade => identidade.Identificador == identificadorIdentidade
                    && identidade.Situacao == SituacaoCadastro.Ativo,
                    tokenCancelamento);
            if (!identidadeAtiva)
            {
                await transacao.RollbackAsync(CancellationToken.None);
                _contexto.ChangeTracker.Clear();
                return false;
            }

            _contexto.TokensRenovacao.Add(new RegistroTokenRenovacao(
                Guid.NewGuid(),
                identificadorIdentidade,
                identificadorFamilia,
                CalcularHash(tokenRenovacao),
                agoraUtc,
                expiraEmUtc));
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

    public async Task<RegistroTokenRenovacaoConsultado?> ObterPorToken(
        string tokenRenovacao,
        CancellationToken tokenCancelamento)
    {
        var hashToken = CalcularHash(tokenRenovacao);
        var registro = await _contexto.TokensRenovacao
            .AsNoTracking()
            .SingleOrDefaultAsync(token => token.HashToken == hashToken, tokenCancelamento);
        if (registro is null)
        {
            return null;
        }

        var situacaoIdentidade = await _contexto.Identidades
            .AsNoTracking()
            .Where(identidade => identidade.Identificador == registro.IdentificadorIdentidade)
            .Select(identidade => (SituacaoCadastro?)identidade.Situacao)
            .SingleOrDefaultAsync(tokenCancelamento);
        if (situacaoIdentidade is null)
        {
            return null;
        }

        return new RegistroTokenRenovacaoConsultado(
            registro.Identificador,
            registro.IdentificadorIdentidade,
            registro.IdentificadorFamilia,
            registro.ExpiraEmUtc,
            registro.RevogadoEmUtc,
            registro.IdentificadorSubstituto,
            situacaoIdentidade.Value);
    }

    public async Task<ResultadoRotacaoToken> RotacionarAtomico(
        string tokenAnterior,
        string tokenNovo,
        DateTime agoraUtc,
        DateTime expiraEmUtc,
        CancellationToken tokenCancelamento)
    {
        var hashAnterior = CalcularHash(tokenAnterior);
        var hashNovo = CalcularHash(tokenNovo);
        agoraUtc = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
        expiraEmUtc = DateTime.SpecifyKind(expiraEmUtc, DateTimeKind.Utc);

        await using var transacao = await _contexto.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            tokenCancelamento);
        try
        {
            var anterior = await _contexto.TokensRenovacao
                .AsNoTracking()
                .SingleOrDefaultAsync(token => token.HashToken == hashAnterior, tokenCancelamento);
            if (anterior is null)
            {
                await transacao.RollbackAsync(CancellationToken.None);
                return ResultadoRotacaoToken.NaoEncontrado;
            }

            if (anterior.IdentificadorSubstituto is not null)
            {
                await RevogarFamilia(anterior.IdentificadorFamilia, agoraUtc, tokenCancelamento);
                await transacao.CommitAsync(tokenCancelamento);
                return ResultadoRotacaoToken.ReutilizacaoDetectada;
            }

            if (anterior.RevogadoEmUtc is not null)
            {
                await transacao.RollbackAsync(CancellationToken.None);
                return ResultadoRotacaoToken.Revogado;
            }

            if (anterior.ExpiraEmUtc <= agoraUtc)
            {
                await transacao.RollbackAsync(CancellationToken.None);
                return ResultadoRotacaoToken.Expirado;
            }

            var identidadeAtiva = await _contexto.Identidades
                .AnyAsync(identidade => identidade.Identificador == anterior.IdentificadorIdentidade
                    && identidade.Situacao == SituacaoCadastro.Ativo,
                    tokenCancelamento);
            if (!identidadeAtiva)
            {
                await transacao.RollbackAsync(CancellationToken.None);
                return ResultadoRotacaoToken.IdentidadeInativa;
            }

            var identificadorNovo = Guid.NewGuid();
            var linhasAfetadas = await _contexto.TokensRenovacao
                .Where(token => token.HashToken == hashAnterior
                    && token.RevogadoEmUtc == null
                    && token.IdentificadorSubstituto == null
                    && token.ExpiraEmUtc > agoraUtc)
                .ExecuteUpdateAsync(atualizacao => atualizacao
                    .SetProperty(token => token.RevogadoEmUtc, agoraUtc)
                    .SetProperty(token => token.IdentificadorSubstituto, identificadorNovo),
                    tokenCancelamento);

            if (linhasAfetadas != 1)
            {
                var registroAtual = await _contexto.TokensRenovacao
                    .AsNoTracking()
                    .SingleOrDefaultAsync(token => token.HashToken == hashAnterior, tokenCancelamento);
                if (registroAtual?.IdentificadorSubstituto is not null)
                {
                    await RevogarFamilia(registroAtual.IdentificadorFamilia, agoraUtc, tokenCancelamento);
                    await transacao.CommitAsync(tokenCancelamento);
                    return ResultadoRotacaoToken.ReutilizacaoDetectada;
                }

                await transacao.RollbackAsync(CancellationToken.None);
                return ResultadoRotacaoToken.Revogado;
            }

            _contexto.TokensRenovacao.Add(new RegistroTokenRenovacao(
                identificadorNovo,
                anterior.IdentificadorIdentidade,
                anterior.IdentificadorFamilia,
                hashNovo,
                agoraUtc,
                expiraEmUtc));
            await _contexto.SaveChangesAsync(tokenCancelamento);
            await transacao.CommitAsync(tokenCancelamento);
            _contexto.ChangeTracker.Clear();
            return ResultadoRotacaoToken.Rotacionado;
        }
        catch
        {
            await transacao.RollbackAsync(CancellationToken.None);
            _contexto.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task RevogarFamiliaPorToken(
        string tokenRenovacao,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento)
    {
        var hashToken = CalcularHash(tokenRenovacao);
        agoraUtc = DateTime.SpecifyKind(agoraUtc, DateTimeKind.Utc);
        var identificadorFamilia = await _contexto.TokensRenovacao
            .AsNoTracking()
            .Where(token => token.HashToken == hashToken)
            .Select(token => (Guid?)token.IdentificadorFamilia)
            .SingleOrDefaultAsync(tokenCancelamento);

        if (identificadorFamilia is { } familia)
        {
            await RevogarFamilia(familia, agoraUtc, tokenCancelamento);
        }
    }

    private Task<int> RevogarFamilia(
        Guid identificadorFamilia,
        DateTime agoraUtc,
        CancellationToken tokenCancelamento) =>
        _contexto.TokensRenovacao
            .Where(token => token.IdentificadorFamilia == identificadorFamilia
                && token.RevogadoEmUtc == null)
            .ExecuteUpdateAsync(atualizacao => atualizacao.SetProperty(
                token => token.RevogadoEmUtc,
                agoraUtc), tokenCancelamento);

    private static string CalcularHash(string tokenRenovacao)
    {
        if (string.IsNullOrWhiteSpace(tokenRenovacao))
        {
            throw new ArgumentException("O token de renovação é obrigatório.", nameof(tokenRenovacao));
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tokenRenovacao)));
    }
}
