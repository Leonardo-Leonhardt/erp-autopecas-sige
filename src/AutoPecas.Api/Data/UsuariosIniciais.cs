using System.Security.Cryptography;
using AutoPecas.Api.Domain;
using AutoPecas.Api.Services;

namespace AutoPecas.Api.Data;

/// <summary>
/// Cria os usuários iniciais quando o banco ainda não tem nenhum. O seed de peças e vendas
/// (<see cref="DadosIniciais"/>) é independente, pois só roda em banco sem catálogo.
/// </summary>
public static class UsuariosIniciais
{
    /// <summary>Senha dos usuários de demonstração. Só vale em Development, sem <c>Acesso:SenhaInicial</c>.</summary>
    public const string SenhaDemonstracao = "Autopecas@2026";

    public static void Popular(AppDbContext db, IConfiguration config, IHostEnvironment ambiente, ILogger logger)
    {
        if (db.Usuarios.Any()) return;

        var senhaConfigurada = config["Acesso:SenhaInicial"];
        var demonstracao = string.IsNullOrWhiteSpace(senhaConfigurada) && ambiente.IsDevelopment();

        string senha;
        if (!string.IsNullOrWhiteSpace(senhaConfigurada)) senha = senhaConfigurada;
        else if (demonstracao) senha = SenhaDemonstracao;
        else
        {
            senha = GerarSenhaAleatoria();
            logger.LogWarning(
                "Usuários iniciais criados (roberto, juliana, carlos) com a senha provisória: {Senha} " +
                "— ela será exigida a troca no primeiro acesso. Para definir a sua, use Acesso:SenhaInicial.", senha);
        }

        ValidarSenhaInicial(senha);

        var agora = DateTime.Now;
        (string Nome, string Login, PerfilUsuario Perfil)[] usuarios =
        [
            ("Roberto G.", "roberto", PerfilUsuario.Gestor),
            ("Juliana S.", "juliana", PerfilUsuario.Vendedor),
            ("Carlos M.", "carlos", PerfilUsuario.Vendedor),
        ];

        db.Usuarios.AddRange(usuarios.Select(u => new Usuario
        {
            Nome = u.Nome,
            Login = u.Login,
            SenhaHash = SenhaHasher.Gerar(senha),
            Perfil = u.Perfil,
            Ativo = true,
            // Na demonstração o login é direto; em qualquer outro caso a senha inicial é provisória.
            TrocarSenha = !demonstracao,
            CriadoEm = agora,
        }));
        db.SaveChanges();
    }

    private static void ValidarSenhaInicial(string senha)
    {
        try
        {
            AuthService.ValidarNovaSenha(senha, "");
        }
        catch (RegraNegocioException ex)
        {
            throw new InvalidOperationException($"Acesso:SenhaInicial inválida: {ex.Message}");
        }
    }

    private static string GerarSenhaAleatoria()
    {
        const string letras = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ";
        const string numeros = "23456789";
        const string todos = letras + numeros;

        var caracteres = new char[16];
        for (var i = 0; i < caracteres.Length; i++)
            caracteres[i] = todos[RandomNumberGenerator.GetInt32(todos.Length)];
        // Garante pelo menos uma letra e um número, para passar na política de senha.
        caracteres[0] = letras[RandomNumberGenerator.GetInt32(letras.Length)];
        caracteres[1] = numeros[RandomNumberGenerator.GetInt32(numeros.Length)];
        return new string(caracteres);
    }
}
