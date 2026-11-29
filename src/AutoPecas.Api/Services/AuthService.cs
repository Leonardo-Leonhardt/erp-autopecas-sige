using System.Security.Claims;
using AutoPecas.Api.Data;
using AutoPecas.Api.Domain;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace AutoPecas.Api.Services;

/// <summary>Nomes dos claims próprios gravados no cookie de sessão.</summary>
public static class ClaimsDoSistema
{
    public const string Carimbo = "autopecas:carimbo";
    public const string TrocarSenha = "autopecas:trocar-senha";
}

public static class ClaimsExtensions
{
    /// <summary>Nome do usuário logado, gravado como responsável em vendas e movimentações.</summary>
    public static string NomeUsuario(this ClaimsPrincipal usuario) =>
        usuario.FindFirst(ClaimTypes.Name)?.Value ?? "Sistema";

    public static int IdUsuario(this ClaimsPrincipal usuario) =>
        int.TryParse(usuario.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;

    /// <summary>Usado nas regras que dependem do perfil dentro de uma mesma rota (desconto, devolução).</summary>
    public static bool EhGestor(this ClaimsPrincipal usuario) => usuario.IsInRole(nameof(PerfilUsuario.Gestor));
}

/// <summary>Autenticação: login com bloqueio temporário após tentativas erradas e troca de senha.</summary>
public class AuthService(AppDbContext db)
{
    public const int MaxFalhas = 5;
    public static readonly TimeSpan TempoBloqueio = TimeSpan.FromMinutes(5);

    private const string CredenciaisInvalidas = "Usuário ou senha inválidos.";

    // Verificado quando o login não existe, para que a resposta demore o mesmo tempo
    // e não revele quais logins estão cadastrados.
    private static readonly Lazy<string> HashFalso = new(() => SenhaHasher.Gerar("senha-inexistente"));

    public async Task<Usuario> AutenticarAsync(string? loginInformado, string? senha)
    {
        var login = NormalizarLogin(loginInformado);
        var usuario = string.IsNullOrEmpty(login) ? null : await db.Usuarios.FirstOrDefaultAsync(u => u.Login == login);
        var agora = DateTime.Now;

        if (usuario is null)
        {
            SenhaHasher.Verificar(senha ?? "", HashFalso.Value);
            throw new RegraNegocioException(CredenciaisInvalidas, StatusCodes.Status401Unauthorized);
        }

        if (usuario.BloqueadoAte is DateTime ate && ate > agora)
        {
            var minutos = (int)Math.Ceiling((ate - agora).TotalMinutes);
            throw new RegraNegocioException(
                $"Acesso bloqueado por excesso de tentativas. Tente novamente em {minutos} min.",
                StatusCodes.Status429TooManyRequests);
        }

        // Usuário inativo recebe a mesma resposta de senha errada.
        var senhaCorreta = SenhaHasher.Verificar(senha ?? "", usuario.SenhaHash);
        if (!senhaCorreta || !usuario.Ativo)
        {
            if (usuario.Ativo)
            {
                usuario.FalhasLogin++;
                if (usuario.FalhasLogin >= MaxFalhas)
                {
                    usuario.BloqueadoAte = agora + TempoBloqueio;
                    usuario.FalhasLogin = 0;
                }
                await db.SaveChangesAsync();
            }
            throw new RegraNegocioException(CredenciaisInvalidas, StatusCodes.Status401Unauthorized);
        }

        usuario.FalhasLogin = 0;
        usuario.BloqueadoAte = null;
        usuario.UltimoAcesso = agora;
        await db.SaveChangesAsync();
        return usuario;
    }

    public async Task<UsuarioLogadoDto> ObterAsync(int id) =>
        UsuarioLogadoDto.De(await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id)
                            ?? throw RegraNegocioException.NaoEncontrado("Usuário não encontrado."));

    public async Task<Usuario> TrocarSenhaAsync(int id, string? senhaAtual, string? novaSenha)
    {
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == id)
                      ?? throw RegraNegocioException.NaoEncontrado("Usuário não encontrado.");

        if (!SenhaHasher.Verificar(senhaAtual ?? "", usuario.SenhaHash))
            throw new RegraNegocioException("A senha atual está incorreta.");
        if (novaSenha == senhaAtual)
            throw new RegraNegocioException("A nova senha deve ser diferente da atual.");

        ValidarNovaSenha(novaSenha, usuario.Login);
        usuario.SenhaHash = SenhaHasher.Gerar(novaSenha!);
        usuario.Carimbo = Guid.NewGuid().ToString("N");
        usuario.TrocarSenha = false;
        await db.SaveChangesAsync();
        return usuario;
    }

    public static string NormalizarLogin(string? login) => (login ?? "").Trim().ToLowerInvariant();

    /// <summary>Política de senha: 8 a 128 caracteres, com letra e número, e diferente do login.</summary>
    public static void ValidarNovaSenha(string? senha, string login)
    {
        if (string.IsNullOrEmpty(senha) || senha.Length < 8)
            throw new RegraNegocioException("A senha deve ter pelo menos 8 caracteres.");
        if (senha.Length > 128)
            throw new RegraNegocioException("A senha deve ter no máximo 128 caracteres.");
        if (!senha.Any(char.IsLetter) || !senha.Any(char.IsDigit))
            throw new RegraNegocioException("A senha deve conter letras e números.");
        if (string.Equals(senha, login, StringComparison.OrdinalIgnoreCase))
            throw new RegraNegocioException("A senha não pode ser igual ao login.");
    }

    /// <summary>Identidade gravada no cookie. O perfil vira o papel (role) usado nas políticas de acesso.</summary>
    public static ClaimsPrincipal CriarPrincipal(Usuario u)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new(ClaimTypes.Name, u.Nome),
            new(ClaimTypes.Role, u.Perfil.ToString()),
            new(ClaimsDoSistema.Carimbo, u.Carimbo),
            new(ClaimsDoSistema.TrocarSenha, u.TrocarSenha ? "1" : "0"),
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }
}
