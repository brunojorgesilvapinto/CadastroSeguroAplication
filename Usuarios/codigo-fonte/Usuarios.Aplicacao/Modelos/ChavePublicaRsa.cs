namespace Usuarios.Aplicacao.Modelos;

public sealed record ChavePublicaRsa(
    string IdentificadorChave,
    string ModuloBase64Url,
    string ExpoenteBase64Url);
