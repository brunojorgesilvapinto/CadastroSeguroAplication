using System.Security.Cryptography;
using System.Text;
using Identidade.Aplicacao.Contratos;
using Identidade.Aplicacao.Modelos;
using Microsoft.AspNetCore.DataProtection;

namespace Identidade.Infraestrutura.Seguranca;

public sealed class ProtecaoSegredoConsulta : IProtecaoSegredoConsulta
{
    private readonly IDataProtector _protetor;

    public ProtecaoSegredoConsulta(IDataProtectionProvider provedor)
    {
        ArgumentNullException.ThrowIfNull(provedor);
        _protetor = provedor.CreateProtector("Identidade.SegredoConsulta.v1");
    }

    public Task<MaterialSegredoConsulta> Criar(CancellationToken tokenCancelamento)
    {
        tokenCancelamento.ThrowIfCancellationRequested();

        var segredo = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var verificador = CalcularVerificador(segredo);
        var valorProtegido = _protetor.Protect(segredo);

        return Task.FromResult(new MaterialSegredoConsulta(segredo, verificador, valorProtegido));
    }

    public Task<string> Recuperar(string valorProtegido, CancellationToken tokenCancelamento)
    {
        tokenCancelamento.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(valorProtegido);

        return Task.FromResult(_protetor.Unprotect(valorProtegido));
    }

    public Task<bool> Verificar(string segredo, string verificador, CancellationToken tokenCancelamento)
    {
        tokenCancelamento.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(segredo) || string.IsNullOrEmpty(verificador))
        {
            return Task.FromResult(false);
        }

        try
        {
            var verificadorRecebido = Convert.FromHexString(verificador);
            var verificadorCalculado = Convert.FromHexString(CalcularVerificador(segredo));
            return Task.FromResult(CryptographicOperations.FixedTimeEquals(
                verificadorRecebido,
                verificadorCalculado));
        }
        catch (FormatException)
        {
            return Task.FromResult(false);
        }
    }

    private static string CalcularVerificador(string segredo) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(segredo)));
}
