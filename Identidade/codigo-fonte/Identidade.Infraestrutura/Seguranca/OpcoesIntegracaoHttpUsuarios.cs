using Microsoft.Extensions.Hosting;

namespace Identidade.Infraestrutura.Seguranca;

public sealed class OpcoesIntegracaoHttpUsuarios
{
    public string? EnderecoBase { get; set; }

    public int TempoLimiteSegundos { get; set; } = 10;

    public bool PermitirHttpLocal { get; set; }

    public void Validar(IHostEnvironment ambiente)
    {
        ArgumentNullException.ThrowIfNull(ambiente);
        if (TempoLimiteSegundos < 1)
        {
            throw new InvalidOperationException("Usuarios:TempoLimiteSegundos deve ser maior que zero.");
        }

        if (string.IsNullOrWhiteSpace(EnderecoBase))
        {
            return;
        }

        if (!Uri.TryCreate(EnderecoBase, UriKind.Absolute, out var endereco)
            || endereco.UserInfo.Length != 0
            || (endereco.Scheme != Uri.UriSchemeHttp && endereco.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("Usuarios:EnderecoBase deve ser uma URL HTTP(S) válida e não conter credenciais.");
        }

        if (endereco.Scheme == Uri.UriSchemeHttp
            && (!ambiente.IsDevelopment() || !PermitirHttpLocal || !endereco.IsLoopback))
        {
            throw new InvalidOperationException(
                "HTTP só é permitido para uma URL loopback quando PermitirHttpLocal está habilitado em Development.");
        }
    }
}
