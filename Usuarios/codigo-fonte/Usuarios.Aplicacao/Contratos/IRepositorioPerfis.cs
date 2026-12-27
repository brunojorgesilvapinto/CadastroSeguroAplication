using Usuarios.Aplicacao.Modelos;
using Usuarios.Dominio;

namespace Usuarios.Aplicacao.Contratos;

public interface IRepositorioPerfis
{
    Task<ResultadoPersistenciaPerfil> CriarAtomicoAsync(
        PerfilUsuario perfil,
        Guid identificadorOperacao,
        CancellationToken tokenCancelamento);
}
