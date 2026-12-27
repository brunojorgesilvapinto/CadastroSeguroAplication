using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Usuarios.API.Modelos;

/// <summary>Corpo da solicitação para criar um perfil a partir de uma identidade existente.</summary>
public sealed record RequisicaoCriacaoPerfilHttp
{
    /// <summary>Identificador GUID não vazio pertencente à API de Identidade.</summary>
    [JsonPropertyName("IdentidadeId")]
    [Required]
    public Guid? IdentidadeId { get; init; }
}
