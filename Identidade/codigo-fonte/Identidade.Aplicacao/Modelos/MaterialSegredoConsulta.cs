namespace Identidade.Aplicacao.Modelos;

public sealed record MaterialSegredoConsulta(
    string Segredo,
    string Verificador,
    string ValorProtegido);
