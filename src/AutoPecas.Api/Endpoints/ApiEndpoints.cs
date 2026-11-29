using System.Security.Claims;
using AutoPecas.Api.Data;
using AutoPecas.Api.Domain;
using AutoPecas.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace AutoPecas.Api.Endpoints;

public static class ApiEndpoints
{
    public static void MapApi(this WebApplication app)
    {
        // Toda a API exige login. Só /auth/login e /auth/logout são abertos; as rotas
        // administrativas pedem o perfil Gestor (veja Politicas).
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapAuth();
        api.MapUsuarios();

        // O responsável por cada operação é sempre o usuário logado: o nome informado pelo cliente é ignorado.
        api.MapGet("/dashboard", (DashboardService s) => s.ObterAsync()).RequireAuthorization(Politicas.Gestor);

        // ---------- Catálogo e estoque ----------
        var pecas = api.MapGroup("/pecas");
        pecas.MapGet("/", (EstoqueService s, string? busca, StatusEstoque? status, string? categoria) =>
            s.ListarAsync(busca, status, categoria));
        pecas.MapGet("/categorias", (EstoqueService s) => s.CategoriasAsync());
        pecas.MapGet("/{id:int}", (EstoqueService s, int id) => s.DetalharAsync(id));
        pecas.MapPost("/", async (EstoqueService s, PecaRequest req, ClaimsPrincipal user) =>
        {
            var peca = await s.CriarAsync(req with { Usuario = user.NomeUsuario() });
            return Results.Created($"/api/pecas/{peca.Id}", peca);
        }).RequireAuthorization(Politicas.Gestor);
        pecas.MapPut("/{id:int}", (EstoqueService s, int id, PecaRequest req, ClaimsPrincipal user) =>
            s.AtualizarAsync(id, req with { Usuario = user.NomeUsuario() })).RequireAuthorization(Politicas.Gestor);
        pecas.MapPost("/{id:int}/ajustes", (EstoqueService s, int id, AjusteRequest req, ClaimsPrincipal user) =>
            s.AjustarAsync(id, req with { Usuario = user.NomeUsuario() })).RequireAuthorization(Politicas.Gestor);

        api.MapGet("/movimentacoes", (EstoqueService s, int? pecaId, TipoMovimentacao? tipo, int? limite) =>
            s.MovimentacoesAsync(pecaId, tipo, Math.Clamp(limite ?? 100, 1, 500)));

        // ---------- Vendas ----------
        var vendas = api.MapGroup("/vendas");
        vendas.MapGet("/", (VendaService s, StatusVenda? status, int? limite) =>
            s.ListarAsync(status, Math.Clamp(limite ?? 50, 1, 200)));
        vendas.MapGet("/{id:int}", (VendaService s, int id) => s.ObterAsync(id));
        vendas.MapPost("/", async (VendaService s, NovaVendaRequest req, ClaimsPrincipal user) =>
        {
            var venda = await s.CriarAsync(req with { Usuario = user.NomeUsuario() });
            return Results.Created($"/api/vendas/{venda.Id}", venda);
        });
        vendas.MapPost("/{id:int}/finalizar", (VendaService s, int id, ClaimsPrincipal user) =>
            s.FinalizarAsync(id, user.NomeUsuario()));
        vendas.MapPost("/{id:int}/cancelar", (VendaService s, int id, ClaimsPrincipal user) =>
            s.CancelarAsync(id, user.NomeUsuario()));

        // ---------- Reposição e compras (Gestor) ----------
        api.MapGet("/reposicao", (ReposicaoService s) => s.CalcularAsync()).RequireAuthorization(Politicas.Gestor);

        var compras = api.MapGroup("/compras").RequireAuthorization(Politicas.Gestor);
        compras.MapGet("/", (ReposicaoService s, StatusCompra? status) => s.ListarPedidosAsync(status));
        compras.MapPost("/", (ReposicaoService s, NovoPedidoCompraRequest req, ClaimsPrincipal user) =>
            s.GerarPedidosAsync(req with { Usuario = user.NomeUsuario() }));
        compras.MapPost("/{id:int}/receber", (ReposicaoService s, int id, ReceberCompraRequest req, ClaimsPrincipal user) =>
            s.ReceberAsync(id, req with { Usuario = user.NomeUsuario() }));
        compras.MapPost("/{id:int}/cancelar", (ReposicaoService s, int id) => s.CancelarPedidoAsync(id));

        // ---------- Cadastros de apoio ----------
        api.MapGet("/clientes", (AppDbContext db) => db.Clientes.AsNoTracking().OrderBy(c => c.Id).ToListAsync());
        api.MapGet("/fornecedores", (AppDbContext db) => db.Fornecedores.AsNoTracking().OrderBy(f => f.Nome).ToListAsync())
            .RequireAuthorization(Politicas.Gestor);
    }

    /// <summary>Converte erros de regra de negócio e de concorrência em respostas JSON legíveis pelo frontend.</summary>
    public static void UseTratamentoDeErros(this WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            try
            {
                await next(ctx);
            }
            catch (RegraNegocioException ex)
            {
                ctx.Response.StatusCode = ex.StatusCode;
                await ctx.Response.WriteAsJsonAsync(new { erro = ex.Message });
            }
            catch (DbUpdateConcurrencyException)
            {
                ctx.Response.StatusCode = StatusCodes.Status409Conflict;
                await ctx.Response.WriteAsJsonAsync(new
                {
                    erro = "O estoque foi alterado por outra operação ao mesmo tempo. Atualize a tela e tente novamente.",
                });
            }
        });
    }
}
