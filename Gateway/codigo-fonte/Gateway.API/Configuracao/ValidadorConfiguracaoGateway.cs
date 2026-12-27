using System.Globalization;

namespace Gateway.API.Configuracao;

internal static class ValidadorConfiguracaoGateway
{
    private const string CaminhoEnderecoIdentidade =
        "ReverseProxy:Clusters:identidade:Destinations:identidade:Address";

    public static void Validar(IConfiguration configuracao, IHostEnvironment ambiente)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        ArgumentNullException.ThrowIfNull(ambiente);

        ValidarHosts(configuracao["AllowedHosts"], ambiente);
        ValidarEnderecoIdentidade(configuracao[CaminhoEnderecoIdentidade]);
        ValidarRotas(configuracao.GetSection("ReverseProxy:Routes"));
        ValidarTempoLimite(configuracao["ReverseProxy:Clusters:identidade:HttpRequest:ActivityTimeout"]);
        ValidarProxiesConfiaveis(configuracao.GetSection("Proxies:EnderecosConfiaveis").Get<string[]>() ?? []);
    }

    private static void ValidarHosts(string? hosts, IHostEnvironment ambiente)
    {
        if (ambiente.IsDevelopment() || ambiente.IsEnvironment("Testing"))
        {
            return;
        }

        var valores = hosts?.Split(
            ';',
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];

        if (valores.Length == 0 || valores.Any(valor => valor is "*" or "+" || valor.Contains('*')))
        {
            throw new InvalidOperationException(
                "AllowedHosts deve enumerar hosts específicos fora de Development e Testing.");
        }
    }

    private static void ValidarEnderecoIdentidade(string? endereco)
    {
        if (string.IsNullOrWhiteSpace(endereco))
        {
            throw new InvalidOperationException(
                "A configuração do destino YARP da Identidade é obrigatória.");
        }

        if (!Uri.TryCreate(endereco, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !uri.AbsolutePath.EndsWith("/", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "O destino YARP da Identidade deve ser uma URL HTTP(S) absoluta, sem credenciais e terminada por '/'.");
        }
    }

    private static void ValidarRotas(IConfigurationSection rotas)
    {
        var ids = rotas.GetChildren()
            .Select(rota => rota.Key)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var esperadas = RotasGateway.ExternasAprovadas.Keys
            .Order(StringComparer.Ordinal)
            .ToArray();

        if (!ids.SequenceEqual(esperadas, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                "A configuração YARP deve conter exatamente as cinco rotas externas aprovadas da Identidade.");
        }

        foreach (var rotaAprovada in RotasGateway.ExternasAprovadas)
        {
            var rota = rotas.GetSection(rotaAprovada.Key);
            var metodos = rota.GetSection("Match:Methods").Get<string[]>() ?? [];

            if (!string.Equals(rota["ClusterId"], RotasGateway.ClusterIdentidade, StringComparison.Ordinal)
                || !string.Equals(rota["AuthorizationPolicy"], "Anonymous", StringComparison.Ordinal)
                || !string.Equals(rota["Match:Path"], rotaAprovada.Value.Caminho, StringComparison.Ordinal)
                || metodos.Length != 1
                || !string.Equals(metodos[0], rotaAprovada.Value.Metodo, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "A configuração YARP contém uma rota que não corresponde aos métodos e caminhos externos aprovados.");
            }
        }
    }

    private static void ValidarTempoLimite(string? valor)
    {
        if (!TimeSpan.TryParse(valor, CultureInfo.InvariantCulture, out var tempoLimite)
            || tempoLimite <= TimeSpan.Zero)
        {
            throw new InvalidOperationException(
                "ReverseProxy:Clusters:identidade:HttpRequest:ActivityTimeout deve ser um intervalo positivo.");
        }
    }

    private static void ValidarProxiesConfiaveis(IEnumerable<string> valores)
    {
        foreach (var valor in valores)
        {
            if (!System.Net.IPAddress.TryParse(valor, out _)
                && !System.Net.IPNetwork.TryParse(valor, out _))
            {
                throw new InvalidOperationException(
                    "Proxies:EnderecosConfiaveis deve conter endereços IP ou redes CIDR válidos.");
            }
        }
    }
}
