namespace Identidade.Aplicacao.Modelos;

public sealed class OpcoesCaixaSaida
{
    public int TentativasSincronas { get; set; } = 2;

    public int IntervaloConsultaSegundos { get; set; } = 30;

    public int IntervaloInicialSegundos { get; set; } = 5;

    public double FatorCrescimento { get; set; } = 2;

    public int IntervaloMaximoMinutos { get; set; } = 15;

    public bool JitterHabilitado { get; set; } = true;

    public int DuracaoConcessaoSegundos { get; set; } = 45;

    public int IntervaloRenovacaoConcessaoSegundos { get; set; } = 15;

    public int MaximoEventosPorCiclo { get; set; } = 20;

    public void Validar()
    {
        if (TentativasSincronas is < 1 or > 2
            || IntervaloConsultaSegundos < 1
            || IntervaloInicialSegundos < 1
            || FatorCrescimento < 1
            || !double.IsFinite(FatorCrescimento)
            || IntervaloMaximoMinutos < 1
            || DuracaoConcessaoSegundos < 1
            || IntervaloRenovacaoConcessaoSegundos < 1
            || IntervaloRenovacaoConcessaoSegundos >= DuracaoConcessaoSegundos
            || MaximoEventosPorCiclo < 1)
        {
            throw new InvalidOperationException("A configuração da caixa de saída contém valores inválidos.");
        }
    }
}
