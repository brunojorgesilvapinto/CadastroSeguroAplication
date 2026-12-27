namespace Gateway.API.Configuracao;

internal static class RotasGateway
{
    public const string ClusterIdentidade = "identidade";

    public static IReadOnlyDictionary<string, (string Caminho, string Metodo)> ExternasAprovadas { get; } =
        new Dictionary<string, (string Caminho, string Metodo)>(StringComparer.Ordinal)
        {
            ["cadastro-criar"] = ("/api/v1/cadastros", "POST"),
            ["cadastro-consultar-status"] = ("/api/v1/cadastros/{identificadorIdentidade:guid}/status", "GET"),
            ["autenticacao-credenciais"] = ("/api/v1/autenticacao", "POST"),
            ["autenticacao-renovar"] = ("/api/v1/autenticacao/renovar", "POST"),
            ["autenticacao-revogar"] = ("/api/v1/autenticacao/revogar", "POST")
        };
}
