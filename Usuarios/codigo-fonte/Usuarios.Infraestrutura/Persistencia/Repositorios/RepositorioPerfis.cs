using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MySql.Data.MySqlClient;
using Usuarios.Aplicacao.Contratos;
using Usuarios.Aplicacao.Modelos;
using Usuarios.Dominio;
using Usuarios.Infraestrutura.Persistencia.Entidades;

namespace Usuarios.Infraestrutura.Persistencia.Repositorios;

public sealed class RepositorioPerfis : IRepositorioPerfis, IRepositorioDisponibilidadeBanco
{
    private readonly ContextoUsuarios _contexto;
    private readonly ILogger<RepositorioPerfis> _registroEventos;

    public RepositorioPerfis(
        ContextoUsuarios contexto,
        ILogger<RepositorioPerfis> registroEventos)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
    }

    public async Task<ResultadoPersistenciaPerfil> CriarAtomicoAsync(
        PerfilUsuario perfil,
        Guid identificadorOperacao,
        CancellationToken tokenCancelamento)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        if (identificadorOperacao == Guid.Empty)
        {
            throw new ArgumentException("O identificador da operação não pode ser vazio.", nameof(identificadorOperacao));
        }

        try
        {
            DbUpdateException? erroPersistencia = null;
            await using (var transacao = await _contexto.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                tokenCancelamento))
            {
                var operacaoExistente = await _contexto.OperacoesIdempotencia
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        operacao => operacao.IdentificadorOperacao == identificadorOperacao,
                        tokenCancelamento);

                if (operacaoExistente is not null)
                {
                    await transacao.CommitAsync(tokenCancelamento);
                    return operacaoExistente.IdentidadeId == perfil.IdentidadeId
                        ? ResultadoPersistenciaPerfil.RepeticaoIdempotente
                        : ResultadoPersistenciaPerfil.Conflito;
                }

                var perfilExistente = await _contexto.Perfis
                    .AsNoTracking()
                    .AnyAsync(outro => outro.IdentidadeId == perfil.IdentidadeId, tokenCancelamento);
                if (perfilExistente)
                {
                    var operacaoConcorrente = await _contexto.OperacoesIdempotencia
                        .AsNoTracking()
                        .SingleOrDefaultAsync(
                            operacao => operacao.IdentificadorOperacao == identificadorOperacao,
                            tokenCancelamento);
                    await transacao.CommitAsync(tokenCancelamento);
                    return operacaoConcorrente?.IdentidadeId == perfil.IdentidadeId
                        ? ResultadoPersistenciaPerfil.RepeticaoIdempotente
                        : ResultadoPersistenciaPerfil.Conflito;
                }

                _contexto.Perfis.Add(perfil);
                _contexto.OperacoesIdempotencia.Add(
                    new OperacaoIdempotencia(identificadorOperacao, perfil.IdentidadeId));

                try
                {
                    await _contexto.SaveChangesAsync(tokenCancelamento);
                    await transacao.CommitAsync(tokenCancelamento);
                    return ResultadoPersistenciaPerfil.Criado;
                }
                catch (DbUpdateException excecao)
                {
                    await transacao.RollbackAsync(CancellationToken.None);
                    _contexto.ChangeTracker.Clear();
                    erroPersistencia = excecao;
                }
            }

            var resultadoConcorrente = await ClassificarEstadoConcorrenteAsync(
                identificadorOperacao,
                perfil.IdentidadeId,
                tokenCancelamento);
            if (resultadoConcorrente is { } resultado)
            {
                return resultado;
            }

            throw erroPersistencia!;
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (MySqlException excecao)
        {
            _registroEventos.LogWarning(
                excecao,
                "[RepositorioPerfis.CriarAtomicoAsync] O MySQL não concluiu a persistência do perfil.");
            return ResultadoPersistenciaPerfil.FalhaTransitoria;
        }
    }

    public async Task<bool> BancoEEsquemaDisponiveisAsync(CancellationToken tokenCancelamento)
    {
        if (!await _contexto.Database.CanConnectAsync(tokenCancelamento))
        {
            return false;
        }

        var migracoesPendentes = await _contexto.Database.GetPendingMigrationsAsync(tokenCancelamento);
        if (migracoesPendentes.Any())
        {
            return false;
        }

        var conexao = _contexto.Database.GetDbConnection();
        var conexaoAbertaAqui = conexao.State != ConnectionState.Open;
        if (conexaoAbertaAqui)
        {
            await _contexto.Database.OpenConnectionAsync(tokenCancelamento);
        }

        try
        {
            await using var comando = conexao.CreateCommand();
            comando.CommandText = """
                SELECT
                    (SELECT COUNT(*) FROM information_schema.tables
                     WHERE table_schema = DATABASE()
                       AND table_name IN ('PerfisUsuarios', 'OperacoesIdempotencia')) = 2
                    AND
                    (SELECT COUNT(*) FROM information_schema.columns
                     WHERE table_schema = DATABASE()
                       AND data_type = 'char'
                       AND character_maximum_length = 36
                       AND is_nullable = 'NO'
                       AND ((table_name = 'PerfisUsuarios' AND column_name = 'IdentidadeId')
                         OR (table_name = 'OperacoesIdempotencia' AND column_name IN ('IdentificadorOperacao', 'IdentidadeId')))) = 3
                    AND
                    (SELECT COUNT(*) FROM information_schema.table_constraints
                     WHERE constraint_schema = DATABASE()
                       AND constraint_type = 'PRIMARY KEY'
                       AND table_name IN ('PerfisUsuarios', 'OperacoesIdempotencia')) = 2
                    AND
                    (SELECT COUNT(*) FROM information_schema.key_column_usage
                     WHERE constraint_schema = DATABASE()
                       AND constraint_name = 'PRIMARY'
                       AND ((table_name = 'PerfisUsuarios' AND column_name = 'IdentidadeId' AND referenced_table_name IS NULL)
                         OR (table_name = 'OperacoesIdempotencia' AND column_name = 'IdentificadorOperacao' AND referenced_table_name IS NULL))) = 2
                    AND
                    (SELECT COUNT(*) FROM information_schema.key_column_usage
                     WHERE constraint_schema = DATABASE()
                       AND table_name = 'OperacoesIdempotencia'
                       AND constraint_name = 'FK_OperacoesIdempotencia_PerfisUsuarios_IdentidadeId'
                       AND column_name = 'IdentidadeId'
                       AND referenced_table_name = 'PerfisUsuarios'
                       AND referenced_column_name = 'IdentidadeId') = 1;
                """;

            var resultado = await comando.ExecuteScalarAsync(tokenCancelamento);
            return resultado is not null && Convert.ToInt32(resultado, System.Globalization.CultureInfo.InvariantCulture) == 1;
        }
        finally
        {
            if (conexaoAbertaAqui)
            {
                await _contexto.Database.CloseConnectionAsync();
            }
        }
    }

    private async Task<ResultadoPersistenciaPerfil?> ClassificarEstadoConcorrenteAsync(
        Guid identificadorOperacao,
        Guid identidadeId,
        CancellationToken tokenCancelamento)
    {
        var operacaoExistente = await _contexto.OperacoesIdempotencia
            .AsNoTracking()
            .SingleOrDefaultAsync(
                operacao => operacao.IdentificadorOperacao == identificadorOperacao,
                tokenCancelamento);

        if (operacaoExistente is not null)
        {
            return operacaoExistente.IdentidadeId == identidadeId
                ? ResultadoPersistenciaPerfil.RepeticaoIdempotente
                : ResultadoPersistenciaPerfil.Conflito;
        }

        var perfilExistente = await _contexto.Perfis
            .AsNoTracking()
            .AnyAsync(perfil => perfil.IdentidadeId == identidadeId, tokenCancelamento);

        return perfilExistente ? ResultadoPersistenciaPerfil.Conflito : null;
    }
}
