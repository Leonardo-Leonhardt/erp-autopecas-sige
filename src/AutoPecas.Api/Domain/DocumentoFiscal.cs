namespace AutoPecas.Api.Domain;

/// <summary>Validação e formatação de CPF e CNPJ pelos dígitos verificadores (RF11).</summary>
public static class DocumentoFiscal
{
    public static string SomenteDigitos(string? valor) =>
        new((valor ?? "").Where(char.IsDigit).ToArray());

    /// <summary>Valida e devolve o documento formatado. Lança <see cref="RegraNegocioException"/> se for inválido.</summary>
    public static string Normalizar(string valor)
    {
        var d = SomenteDigitos(valor);
        return d.Length switch
        {
            11 when CpfValido(d) => $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}",
            14 when CnpjValido(d) => $"{d[..2]}.{d[2..5]}.{d[5..8]}/{d[8..12]}-{d[12..]}",
            11 => throw new RegraNegocioException("CPF inválido: confira os dígitos."),
            14 => throw new RegraNegocioException("CNPJ inválido: confira os dígitos."),
            _ => throw new RegraNegocioException("Informe um CPF (11 dígitos) ou CNPJ (14 dígitos)."),
        };
    }

    public static string NormalizarCnpj(string valor)
    {
        if (SomenteDigitos(valor).Length != 14) throw new RegraNegocioException("Informe um CNPJ com 14 dígitos.");
        return Normalizar(valor);
    }

    public static bool CpfValido(string digitos)
    {
        if (digitos.Length != 11 || digitos.Distinct().Count() == 1) return false;
        return DigitoVerificador(digitos[..9], [10, 9, 8, 7, 6, 5, 4, 3, 2]) == digitos[9] - '0'
               && DigitoVerificador(digitos[..10], [11, 10, 9, 8, 7, 6, 5, 4, 3, 2]) == digitos[10] - '0';
    }

    public static bool CnpjValido(string digitos)
    {
        if (digitos.Length != 14 || digitos.Distinct().Count() == 1) return false;
        return DigitoVerificador(digitos[..12], [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]) == digitos[12] - '0'
               && DigitoVerificador(digitos[..13], [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]) == digitos[13] - '0';
    }

    private static int DigitoVerificador(string numeros, int[] pesos)
    {
        var soma = numeros.Select((c, i) => (c - '0') * pesos[i]).Sum();
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }
}
