using System.Text.RegularExpressions;
using AutoPecas.Api.Data;
using AutoPecas.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AutoPecas.Api.Services;

/// <summary>Gestão de usuários e perfis (somente Gestor).</summary>
public partial class UsuarioService(AppDbContext db)
{
    [GeneratedRegex("^[a-z0-9._-]{3,30}$")]
    private static partial Regex PadraoLogin();

    public async Task<List<UsuarioDto>> ListarAsync()
    {
        var agora = DateTime.Now;
        var usuarios = await db.Usuarios.AsNoTracking().OrderBy(u => u.Nome).ToListAsync();
        return usuarios.Select(u => UsuarioDto.De(u, agora)).ToList();
    }

    public async Task<UsuarioDto> CriarAsync(NovoUsuarioRequest req)
    {
        var nome = ValidarNome(req.Nome);
        var login = AuthService.NormalizarLogin(req.Login);
        if (!PadraoLogin().IsMatch(login))
            throw new RegraNegocioException("O login deve ter de 3 a 30 caracteres: letras minúsculas, números, ponto, hífen ou sublinhado.");
        if (await db.Usuarios.AnyAsync(u => u.Login == login))
            throw new RegraNegocioException($"Já existe um usuário com o login \"{login}\".", StatusCodes.Status409Conflict);

        AuthService.ValidarNovaSenha(req.Senha, login);

        var usuario = new Usuario
        {
            Nome = nome,
            Login = login,
            SenhaHash = SenhaHasher.Gerar(req.Senha!),
            Perfil = req.Perfil,
            Ativo = true,
            TrocarSenha = true, // a senha definida pelo gestor é provisória
            CriadoEm = DateTime.Now,
        };
        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync();
        return UsuarioDto.De(usuario, DateTime.Now);
    }

    public async Task<UsuarioDto> AtualizarAsync(int id, AtualizarUsuarioRequest req, int solicitanteId)
    {
        var usuario = await Carregar(id);
        usuario.Nome = ValidarNome(req.Nome);

        var perdeAcessoDeGestor = usuario is { Perfil: PerfilUsuario.Gestor, Ativo: true }
                                  && (req.Perfil != PerfilUsuario.Gestor || !req.Ativo);
        if (perdeAcessoDeGestor)
        {
            if (id == solicitanteId)
                throw new RegraNegocioException("Você não pode desativar nem rebaixar o seu próprio usuário.");
            var outrosGestores = await db.Usuarios.CountAsync(u =>
                u.Id != id && u.Ativo && u.Perfil == PerfilUsuario.Gestor);
            if (outrosGestores == 0)
                throw new RegraNegocioException("É preciso manter ao menos um gestor ativo.");
        }

        usuario.Perfil = req.Perfil;
        usuario.Ativo = req.Ativo;
        if (req.Ativo)
        {
            usuario.FalhasLogin = 0;
            usuario.BloqueadoAte = null;
        }
        await db.SaveChangesAsync();
        return UsuarioDto.De(usuario, DateTime.Now);
    }

    /// <summary>Define uma senha provisória: derruba as sessões do usuário, destrava a conta e exige troca no próximo acesso.</summary>
    public async Task<UsuarioDto> RedefinirSenhaAsync(int id, string? novaSenha, int solicitanteId)
    {
        if (id == solicitanteId)
            throw new RegraNegocioException("Para mudar a sua própria senha, use a opção \"Alterar senha\".");

        var usuario = await Carregar(id);
        AuthService.ValidarNovaSenha(novaSenha, usuario.Login);
        usuario.SenhaHash = SenhaHasher.Gerar(novaSenha!);
        usuario.Carimbo = Guid.NewGuid().ToString("N");
        usuario.TrocarSenha = true;
        usuario.FalhasLogin = 0;
        usuario.BloqueadoAte = null;
        await db.SaveChangesAsync();
        return UsuarioDto.De(usuario, DateTime.Now);
    }

    private async Task<Usuario> Carregar(int id) =>
        await db.Usuarios.FirstOrDefaultAsync(u => u.Id == id)
        ?? throw RegraNegocioException.NaoEncontrado("Usuário não encontrado.");

    private static string ValidarNome(string? nome)
    {
        nome = (nome ?? "").Trim();
        if (nome.Length is < 2 or > 100)
            throw new RegraNegocioException("Informe o nome do usuário (2 a 100 caracteres).");
        return nome;
    }
}
