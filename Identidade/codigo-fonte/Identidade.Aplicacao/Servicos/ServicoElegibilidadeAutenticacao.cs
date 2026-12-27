using Identidade.Aplicacao.Contratos;

namespace Identidade.Aplicacao.Servicos;

public sealed class ServicoElegibilidadeAutenticacao
{
    private static readonly ErroAplicacao ErroCredenciaisInvalidas = new(
        CategoriaErroAplicacao.Validacao,
        "CredenciaisInvalidas",
        "As credenciais informadas não são válidas.");
    private static readonly ErroAplicacao ErroFalhaInterna = new(
        CategoriaErroAplicacao.Interna,
        "FalhaVerificacaoCredenciais",
        "Não foi possível verificar as credenciais.");

    private readonly IRepositorioIdentidade _repositorioIdentidade;
    private readonly IRegistroEventos _registroEventos;

    public ServicoElegibilidadeAutenticacao(
        IRepositorioIdentidade repositorioIdentidade,
        IRegistroEventos registroEventos)
    {
        _repositorioIdentidade = repositorioIdentidade
            ?? throw new ArgumentNullException(nameof(repositorioIdentidade), "O repositório de identidade é obrigatório.");
        _registroEventos = registroEventos
            ?? throw new ArgumentNullException(nameof(registroEventos), "O registro de eventos é obrigatório.");
    }

    public async Task<Resultado<bool>> VerificarPodeAutenticar(
        Guid identificadorIdentidade,
        CancellationToken tokenCancelamento)
    {
        try
        {
            var identidade = await _repositorioIdentidade.ObterPorIdentificador(
                identificadorIdentidade,
                tokenCancelamento);

            if (identidade is null)
            {
                return Resultado<bool>.CriarFalha(ErroCredenciaisInvalidas);
            }

            try
            {
                identidade.GarantirQuePodeAutenticar();
            }
            catch (InvalidOperationException)
            {
                return Resultado<bool>.CriarFalha(ErroCredenciaisInvalidas);
            }

            return Resultado<bool>.CriarSucesso(true);
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoElegibilidadeAutenticacao),
                nameof(VerificarPodeAutenticar),
                "Não foi possível verificar a elegibilidade da identidade para autenticação.",
                excecao);

            return Resultado<bool>.CriarFalha(ErroFalhaInterna);
        }
    }
}
