namespace Identidade.API.Configuracao;

public sealed class OpcoesLimitesRequisicoes
{
    public int JanelaSegundos { get; set; } = 60;

    public int CadastrosPorJanela { get; set; } = 10;

    public int AutenticacoesPorJanela { get; set; } = 5;

    public int ConsultasCadastroPorJanela { get; set; } = 10;

    public int OperacoesRefreshPorJanela { get; set; } = 10;

    public int TempoLimiteSegundos { get; set; } = 3;

    public void Validar()
    {
        if (JanelaSegundos is < 1 or > 3600
            || CadastrosPorJanela < 1
            || AutenticacoesPorJanela < 1
            || ConsultasCadastroPorJanela < 1
            || OperacoesRefreshPorJanela < 1
            || TempoLimiteSegundos is < 1 or > 10)
        {
            throw new InvalidOperationException("A configuração de limite de requisições contém valores inválidos.");
        }
    }

    public int ObterLimite(string politica) => politica switch
    {
        "cadastro" => CadastrosPorJanela,
        "autenticacao" => AutenticacoesPorJanela,
        "consulta-cadastro" => ConsultasCadastroPorJanela,
        "refresh-tokens" => OperacoesRefreshPorJanela,
        _ => throw new InvalidOperationException("A política de limite de requisições não é reconhecida.")
    };
}
