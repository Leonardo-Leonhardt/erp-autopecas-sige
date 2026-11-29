using System.Security.Cryptography;

namespace AutoPecas.Api.Services;

/// <summary>
/// Hash de senhas com PBKDF2-HMAC-SHA256 (API nativa do .NET, sem dependências externas),
/// salt aleatório por senha e 600 mil iterações (recomendação OWASP).
/// Formato guardado: <c>PBKDF2-SHA256$iterações$salt(base64)$hash(base64)</c>. As iterações ficam
/// no próprio valor, então é possível aumentá-las no futuro sem invalidar senhas antigas.
/// </summary>
public static class SenhaHasher
{
    private const string Prefixo = "PBKDF2-SHA256";
    private const int TamanhoSalt = 16;
    private const int TamanhoHash = 32;
    private const int Iteracoes = 600_000;

    public static string Gerar(string senha)
    {
        var salt = RandomNumberGenerator.GetBytes(TamanhoSalt);
        var hash = Rfc2898DeriveBytes.Pbkdf2(senha, salt, Iteracoes, HashAlgorithmName.SHA256, TamanhoHash);
        return $"{Prefixo}${Iteracoes}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verificar(string senha, string armazenado)
    {
        var partes = armazenado.Split('$');
        if (partes.Length != 4 || partes[0] != Prefixo || !int.TryParse(partes[1], out var iteracoes) || iteracoes <= 0)
            return false;

        try
        {
            var salt = Convert.FromBase64String(partes[2]);
            var esperado = Convert.FromBase64String(partes[3]);
            if (salt.Length == 0 || esperado.Length == 0) return false;

            var calculado = Rfc2898DeriveBytes.Pbkdf2(senha, salt, iteracoes, HashAlgorithmName.SHA256, esperado.Length);
            // Comparação em tempo constante: não revela quantos bytes iniciais coincidem.
            return CryptographicOperations.FixedTimeEquals(calculado, esperado);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
