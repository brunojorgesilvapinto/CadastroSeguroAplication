using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;

namespace Identidade.Aplicacao.Servicos;

public sealed class ServicoConsultaCadastro : IServicoConsultaCadastro
{
    private const string MensagemConsultaNaoAutorizada = "Cadastro não encontrado ou segredo de consulta inválido.";

    private readonly IRepositorioCadastroIdentidade _repositorio;
    private readonly IProtecaoSegredoConsulta _protecaoSegredo;
    private readonly IRegistroEventos _registroEventos;

    public ServicoConsultaCadastro(
        IRepositorioCadastroIdentidade repositorio,
        IProtecaoSegredoConsulta protecaoSegredo,
        IRegistroEventos registroEventos)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _protecaoSegredo = protecaoSegredo ?? throw new ArgumentNullException(nameof(protecaoSegredo));
        _registroEventos = registroEventos ?? throw new ArgumentNullException(nameof(registroEventos));
    }

    public async Task<Resultado<RespostaConsultaCadastro>> Consultar(
        SolicitacaoConsultaCadastro solicitacao,
        CancellationToken tokenCancelamento)
    {
        try
        {
            tokenCancelamento.ThrowIfCancellationRequested();
            if (solicitacao is null
                || solicitacao.IdentificadorIdentidade == Guid.Empty
                || string.IsNullOrWhiteSpace(solicitacao.SegredoConsulta))
            {
                return Resultado<RespostaConsultaCadastro>.CriarFalha(CriarErroNaoAutorizado());
            }

            var cadastro = await _repositorio.ObterPorIdentificadorIdentidade(
                solicitacao.IdentificadorIdentidade,
                tokenCancelamento);
            if (cadastro is null
                || !await _protecaoSegredo.Verificar(
                    solicitacao.SegredoConsulta,
                    cadastro.VerificadorSegredoConsulta,
                    tokenCancelamento))
            {
                return Resultado<RespostaConsultaCadastro>.CriarFalha(CriarErroNaoAutorizado());
            }

            return Resultado<RespostaConsultaCadastro>.CriarSucesso(
                new RespostaConsultaCadastro(cadastro.IdentificadorIdentidade, cadastro.Situacao));
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoConsultaCadastro),
                nameof(Consultar),
                "Não foi possível consultar o estado do cadastro.",
                excecao);
            return Resultado<RespostaConsultaCadastro>.CriarFalha(
                new ErroAplicacao(
                    CategoriaErroAplicacao.Interna,
                    "FalhaConsultaCadastro",
                    "Não foi possível consultar o estado do cadastro."));
        }
    }

    private static ErroAplicacao CriarErroNaoAutorizado() =>
        new(CategoriaErroAplicacao.FalhaPermanente, "CadastroNaoEncontrado", MensagemConsultaNaoAutorizada);
}
