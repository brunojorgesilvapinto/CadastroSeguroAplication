using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Contratos;

public interface IProtecaoSegredoConsulta
{
    Task<MaterialSegredoConsulta> Criar(CancellationToken tokenCancelamento);

    Task<string> Recuperar(string valorProtegido, CancellationToken tokenCancelamento);

    Task<bool> Verificar(string segredo, string verificador, CancellationToken tokenCancelamento);
}
