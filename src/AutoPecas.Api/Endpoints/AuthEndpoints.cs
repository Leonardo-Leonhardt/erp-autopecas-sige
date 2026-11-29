using System.Security.Claims;
using AutoPecas.Api.Data;
using AutoPecas.Api.Domain;
using AutoPecas.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace AutoPecas.Api.Endpoints;

/// <summary>Nomes das políticas de autorização.</summary>
public static class Politicas
{
    /// <summary>Operações administrativas: cadastro, ajustes, compras, indicadores e usuários.</summary>
    public const string Gestor = "Gestor";
}

public static class AuthEndpoints
{
    /// <summary>
    /// Autenticação por cookie de sessão (HttpOnly, SameSite=Strict). A cada requisição o usuário é conferido
    /// no banco: desativar o usuário, mudar o perfil ou trocar a senha encerra as sessões abertas.
    /// </summary>
    public static void AddAutenticacao(this IServiceCollection services, IConfiguration config)
    {
        var exigirHttps = config.GetValue<bool>("Seguranca:ExigirHttps");

        services
            .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(opcoes =>
            {
                opcoes.Cookie.Name = "autopecas.sessao";
                opcoes.Cookie.HttpOnly = true;
                opcoes.Cookie.SameSite = SameSiteMode.Strict;
                opcoes.Cookie.SecurePolicy = exigirHttps ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
                opcoes.ExpireTimeSpan = TimeSpan.FromHours(8);
                opcoes.SlidingExpiration = true;

                // É uma API consumida por fetch: em vez de redirecionar para uma página de login, responde 401/403.
                opcoes.Events.OnRedirectToLogin = ctx =>
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                opcoes.Events.OnRedirectToAccessDenied = ctx =>
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };

                opcoes.Events.OnValidatePrincipal = async ctx =>
                {
                    var principal = ctx.Principal;
                    var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                    var id = principal?.IdUsuario() ?? 0;
                    var usuario = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);

                    var valido = principal is not null && usuario is not null && usuario.Ativo
                                 && usuario.Perfil.ToString() == principal.FindFirst(ClaimTypes.Role)?.Value
                                 && usuario.Carimbo == principal.FindFirst(ClaimsDoSistema.Carimbo)?.Value;
                    if (!valido)
                    {
                        ctx.RejectPrincipal();
                        await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    }
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Politicas.Gestor, p => p.RequireRole(nameof(PerfilUsuario.Gestor)));
    }

    /// <summary>
    /// Enquanto o usuário estiver com senha provisória, a API só aceita as rotas de /api/auth
    /// (consultar a sessão, trocar a senha e sair). Deve ficar depois de UseAuthentication.
    /// </summary>
    public static void UseExigirTrocaDeSenha(this WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api")
                && !ctx.Request.Path.StartsWithSegments("/api/auth")
                && ctx.User.Identity?.IsAuthenticated == true
                && ctx.User.FindFirst(ClaimsDoSistema.TrocarSenha)?.Value == "1")
            {
                throw new RegraNegocioException(
                    "Defina uma nova senha antes de continuar.", StatusCodes.Status403Forbidden);
            }
            await next(ctx);
        });
    }

    public static void MapAuth(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth");

        auth.MapPost("/login", async (HttpContext http, AuthService s, LoginRequest req) =>
        {
            var usuario = await s.AutenticarAsync(req.Login, req.Senha);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AuthService.CriarPrincipal(usuario));
            return Results.Ok(UsuarioLogadoDto.De(usuario));
        }).AllowAnonymous();

        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).AllowAnonymous();

        auth.MapGet("/me", (ClaimsPrincipal user, AuthService s) => s.ObterAsync(user.IdUsuario()));

        auth.MapPost("/senha", async (HttpContext http, AuthService s, TrocarSenhaRequest req) =>
        {
            var usuario = await s.TrocarSenhaAsync(http.User.IdUsuario(), req.SenhaAtual, req.NovaSenha);
            // Reemite o cookie: o carimbo mudou e a marca de "senha provisória" saiu.
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AuthService.CriarPrincipal(usuario));
            return Results.Ok(UsuarioLogadoDto.De(usuario));
        });
    }

    public static void MapUsuarios(this RouteGroupBuilder api)
    {
        var usuarios = api.MapGroup("/usuarios").RequireAuthorization(Politicas.Gestor);

        usuarios.MapGet("/", (UsuarioService s) => s.ListarAsync());
        usuarios.MapPost("/", async (UsuarioService s, NovoUsuarioRequest req) =>
        {
            var criado = await s.CriarAsync(req);
            return Results.Created($"/api/usuarios/{criado.Id}", criado);
        });
        usuarios.MapPut("/{id:int}", (UsuarioService s, int id, AtualizarUsuarioRequest req, ClaimsPrincipal user) =>
            s.AtualizarAsync(id, req, user.IdUsuario()));
        usuarios.MapPost("/{id:int}/senha", (UsuarioService s, int id, RedefinirSenhaRequest req, ClaimsPrincipal user) =>
            s.RedefinirSenhaAsync(id, req.NovaSenha, user.IdUsuario()));
    }
}
