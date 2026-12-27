using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Identidade.Dominio;

namespace Identidade.Aplicacao.Servicos;

public sealed class ServicoCadastroIdentidade : IServicoCadastroIdentidade
{
    private const string MensagemChaveEmConflito = "A chave de idempotência já foi utilizada com outros dados.";
    private const string MensagemFalhaInterna = "Não foi possível concluir o cadastro da identidade.";
    private const string MensagemFalhaConcorrente = "Não foi possível confirmar o cadastro. Tente novamente.";
    private const int TamanhoMinimoSenha = 12;
    private const int TamanhoMaximoSenha = 128;
    private static readonly TimeSpan DuracaoIdempotencia = TimeSpan.FromHours(24);

    private readonly IRepositorioCadastroIdentidade _repositorioCadastro;
    private readonly IRepositorioIdentidade _repositorioIdentidade;
    private readonly IProtecaoCredenciais _protecaoCredenciais;
    private readonly IImpressaoDigitalCadastro _impressaoDigital;
    private readonly IProtecaoSegredoConsulta _protecaoSegredoConsulta;
    private readonly IRegistroEventos _registroEventos;
    private readonly IServicoProcessamentoCaixaSaida _servicoProcessamento;

    public ServicoCadastroIdentidade(
        IRepositorioCadastroIdentidade repositorioCadastro,
        IRepositorioIdentidade repositorioIdentidade,
        IProtecaoCredenciais protecaoCredenciais,
        IImpressaoDigitalCadastro impressaoDigital,
        IProtecaoSegredoConsulta protecaoSegredoConsulta,
        IRegistroEventos registroEventos,
        IServicoProcessamentoCaixaSaida servicoProcessamento)
    {
        _repositorioCadastro = repositorioCadastro
            ?? throw new ArgumentNullException(nameof(repositorioCadastro), "O repositório de cadastro é obrigatório.");
        _repositorioIdentidade = repositorioIdentidade
            ?? throw new ArgumentNullException(nameof(repositorioIdentidade), "O repositório de identidade é obrigatório.");
        _protecaoCredenciais = protecaoCredenciais
            ?? throw new ArgumentNullException(nameof(protecaoCredenciais), "A proteção de credenciais é obrigatória.");
        _impressaoDigital = impressaoDigital
            ?? throw new ArgumentNullException(nameof(impressaoDigital), "A geração da impressão digital é obrigatória.");
        _protecaoSegredoConsulta = protecaoSegredoConsulta
            ?? throw new ArgumentNullException(nameof(protecaoSegredoConsulta), "A proteção do segredo de consulta é obrigatória.");
        _registroEventos = registroEventos
            ?? throw new ArgumentNullException(nameof(registroEventos), "O registro de eventos é obrigatório.");
        _servicoProcessamento = servicoProcessamento
            ?? throw new ArgumentNullException(nameof(servicoProcessamento), "O processamento da caixa de saída é obrigatório.");
    }

    public async Task<Resultado<RespostaCadastroIdentidade>> Cadastrar(
        SolicitacaoCadastroIdentidade solicitacao,
        CancellationToken tokenCancelamento)
    {
        try
        {
            var errosValidacao = Validar(solicitacao);
            if (errosValidacao.Count > 0)
            {
                return Resultado<RespostaCadastroIdentidade>.CriarFalha(errosValidacao.ToArray());
            }

            _registroEventos.RegistrarInformacao(
                nameof(ServicoCadastroIdentidade),
                nameof(Cadastrar),
                "Iniciando o cadastro da identidade.");

            var solicitacaoNormalizada = solicitacao with
            {
                IdentificadorAcesso = ContaIdentidade.NormalizarIdentificadorAcesso(solicitacao.IdentificadorAcesso)
            };
            var cadastroExistente = await _repositorioCadastro.ObterPorChaveIdempotencia(
                solicitacao.ChaveIdempotencia,
                tokenCancelamento);
            var versaoChaveImpressao = cadastroExistente?.VersaoChaveImpressao
                ?? _impressaoDigital.VersaoChaveAtiva;
            var impressaoDigital = await _impressaoDigital.Gerar(
                solicitacaoNormalizada,
                versaoChaveImpressao,
                tokenCancelamento);

            if (cadastroExistente is not null)
            {
                return await ResolverRepeticao(cadastroExistente, impressaoDigital, tokenCancelamento);
            }

            var identidadeExistente = await _repositorioIdentidade.ObterPorIdentificadorAcesso(
                solicitacaoNormalizada.IdentificadorAcesso,
                tokenCancelamento);
            if (identidadeExistente is not null)
            {
                return Resultado<RespostaCadastroIdentidade>.CriarFalha(
                    CriarErro(
                        CategoriaErroAplicacao.Conflito,
                        "IdentificadorAcessoEmUso",
                        "O identificador de acesso informado já está cadastrado."));
            }

            var hashSenha = await _protecaoCredenciais.GerarHashSenha(solicitacao.Senha, tokenCancelamento);
            var segredoConsulta = await _protecaoSegredoConsulta.Criar(tokenCancelamento);
            var identidade = new ContaIdentidade(
                Guid.NewGuid(),
                solicitacao.IdentificadorAcesso,
                hashSenha);
            var solicitacaoPerfil = new SolicitacaoCriacaoPerfil(identidade.Identificador, Guid.NewGuid());
            var criadoEmUtc = DateTime.UtcNow;
            var cadastroPendente = new DadosCadastroPendente(
                identidade,
                solicitacao.ChaveIdempotencia,
                impressaoDigital,
                versaoChaveImpressao,
                segredoConsulta.Verificador,
                segredoConsulta.ValorProtegido,
                solicitacaoPerfil,
                criadoEmUtc,
                criadoEmUtc.Add(DuracaoIdempotencia));

            var resultadoPersistencia = await _repositorioCadastro.TentarSalvarCadastroPendenteAtomico(
                cadastroPendente,
                tokenCancelamento);

            if (resultadoPersistencia == ResultadoPersistenciaCadastro.IdentificadorAcessoEmUso)
            {
                return Resultado<RespostaCadastroIdentidade>.CriarFalha(
                    CriarErro(
                        CategoriaErroAplicacao.Conflito,
                        "IdentificadorAcessoEmUso",
                        "O identificador de acesso informado já está cadastrado."));
            }

            if (resultadoPersistencia == ResultadoPersistenciaCadastro.ChaveIdempotenciaEmUso)
            {
                cadastroExistente = await _repositorioCadastro.ObterPorChaveIdempotencia(
                    solicitacao.ChaveIdempotencia,
                    tokenCancelamento);

                if (cadastroExistente is null)
                {
                    return Resultado<RespostaCadastroIdentidade>.CriarFalha(
                        CriarErro(CategoriaErroAplicacao.FalhaTransitoria, "CadastroConcorrenteIndeterminado", MensagemFalhaConcorrente));
                }

                return await ResolverRepeticao(cadastroExistente, impressaoDigital, tokenCancelamento);
            }

            if (resultadoPersistencia != ResultadoPersistenciaCadastro.Salvo)
            {
                throw new InvalidOperationException("O repositório retornou um resultado de persistência desconhecido.");
            }

            _registroEventos.RegistrarInformacao(
                nameof(ServicoCadastroIdentidade),
                nameof(Cadastrar),
                "Identidade pendente e evento de criação de perfil persistidos.");

            var resultadoProcessamento = await _servicoProcessamento.ProcessarOperacaoSincrona(
                solicitacaoPerfil.IdentificadorOperacao,
                tokenCancelamento);
            if (!resultadoProcessamento.Sucesso)
            {
                return Resultado<RespostaCadastroIdentidade>.CriarFalha(resultadoProcessamento.Erros.ToArray());
            }

            return Resultado<RespostaCadastroIdentidade>.CriarSucesso(
                new RespostaCadastroIdentidade(
                    identidade.Identificador,
                    resultadoProcessamento.Valor!,
                    segredoConsulta.Segredo));
        }
        catch (OperationCanceledException) when (tokenCancelamento.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception excecao)
        {
            _registroEventos.RegistrarErro(
                nameof(ServicoCadastroIdentidade),
                nameof(Cadastrar),
                "Não foi possível concluir o cadastro da identidade.",
                excecao);

            return Resultado<RespostaCadastroIdentidade>.CriarFalha(
                CriarErro(CategoriaErroAplicacao.Interna, "FalhaCadastroIdentidade", MensagemFalhaInterna));
        }
    }

    private async Task<Resultado<RespostaCadastroIdentidade>> ResolverRepeticao(
        RegistroCadastroIdempotente cadastroExistente,
        string impressaoDigital,
        CancellationToken tokenCancelamento)
    {
        if (!string.Equals(
                cadastroExistente.ImpressaoDigitalSolicitacao,
                impressaoDigital,
                StringComparison.Ordinal))
        {
            return Resultado<RespostaCadastroIdentidade>.CriarFalha(
                CriarErro(CategoriaErroAplicacao.Conflito, "ChaveIdempotenciaEmConflito", MensagemChaveEmConflito));
        }

        var valorProtegido = cadastroExistente.SegredoConsultaProtegido
            ?? throw new InvalidOperationException("A cópia protegida do segredo de consulta expirou.");
        var segredoConsulta = await _protecaoSegredoConsulta.Recuperar(
            valorProtegido,
            tokenCancelamento);

        _registroEventos.RegistrarInformacao(
            nameof(ServicoCadastroIdentidade),
            nameof(Cadastrar),
            "Solicitação idempotente existente recuperada.");

        return Resultado<RespostaCadastroIdentidade>.CriarSucesso(
            new RespostaCadastroIdentidade(
                cadastroExistente.IdentificadorIdentidade,
                cadastroExistente.Situacao,
                segredoConsulta));
    }

    private static IReadOnlyList<ErroAplicacao> Validar(SolicitacaoCadastroIdentidade? solicitacao)
    {
        var erros = new List<ErroAplicacao>();
        if (solicitacao is null)
        {
            erros.Add(CriarErro(
                CategoriaErroAplicacao.Validacao,
                "SolicitacaoCadastroObrigatoria",
                "A solicitação de cadastro é obrigatória."));
            return erros;
        }

        if (string.IsNullOrWhiteSpace(solicitacao.ChaveIdempotencia))
        {
            erros.Add(CriarErro(
                CategoriaErroAplicacao.Validacao,
                "ChaveIdempotenciaObrigatoria",
                "A chave de idempotência é obrigatória."));
        }

        if (string.IsNullOrWhiteSpace(solicitacao.IdentificadorAcesso))
        {
            erros.Add(CriarErro(
                CategoriaErroAplicacao.Validacao,
                "IdentificadorAcessoObrigatorio",
                "O identificador de acesso é obrigatório."));
        }

        if (string.IsNullOrWhiteSpace(solicitacao.Senha))
        {
            erros.Add(CriarErro(
                CategoriaErroAplicacao.Validacao,
                "SenhaObrigatoria",
                "A senha é obrigatória."));
        }
        else if (solicitacao.Senha.Length is < TamanhoMinimoSenha or > TamanhoMaximoSenha)
        {
            erros.Add(CriarErro(
                CategoriaErroAplicacao.Validacao,
                "SenhaForaDaPolitica",
                $"A senha deve conter entre {TamanhoMinimoSenha} e {TamanhoMaximoSenha} caracteres."));
        }

        return erros;
    }

    private static ErroAplicacao CriarErro(
        CategoriaErroAplicacao categoria,
        string codigo,
        string mensagem) => new(categoria, codigo, mensagem);
}
