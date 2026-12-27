using System.Text.Json.Serialization;

namespace Identidade.Aplicacao.Modelos;

/// <summary>Representa o conjunto público de chaves JSON Web Key.</summary>
public sealed record DocumentoChavesPublicas(
    [property: JsonPropertyName("keys")] IReadOnlyList<ChavePublicaJwks> Chaves);

/// <summary>Representa uma chave pública RSA compatível com o formato JWKS.</summary>
public sealed record ChavePublicaJwks(
    [property: JsonPropertyName("kty")] string TipoChave,
    [property: JsonPropertyName("use")] string Uso,
    [property: JsonPropertyName("alg")] string Algoritmo,
    [property: JsonPropertyName("kid")] string IdentificadorChave,
    [property: JsonPropertyName("n")] string Modulo,
    [property: JsonPropertyName("e")] string Expoente);
