using System.Security.Claims;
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
        pecas.MapGet("/", (EstoqueService s, string? busca, StatusEstoque? status, string? categoria, bool? inativas) =>
            s.ListarAsync(busca, status, categoria, inativas ?? false));
        pecas.MapGet("/categorias", (EstoqueService s) => s.CategoriasAsync());
        pecas.MapGet("/{id:int}", (EstoqueService s, int id) => s.DetalharAsync(id));
        pecas.MapPost("/", async (EstoqueService s, PecaRequest req, ClaimsPrincipal user) =>
        {
            var peca = await s.CriarAsync(req with { Usuario = user.NomeUsuario() });
            return Results.Created($"/api/pecas/{peca.Id}", peca);
        }).RequireAuthorization(Politicas.Gestor);
        pecas.MapPut("/{id:int}", (EstoqueService s, int id, PecaRequest req, ClaimsPrincipal user) =>
            s.AtualizarAsync(id, req with { Usuario = user.NomeUsuario() })).RequireAuthorization(Politicas.Gestor);
        pecas.MapPost("/{id:int}/inativar", (EstoqueService s, int id) => s.InativarAsync(id))
            .RequireAuthorization(Politicas.Gestor);
        pecas.MapPost("/{id:int}/reativar", (EstoqueService s, int id) => s.ReativarAsync(id))
            .RequireAuthorization(Politicas.Gestor);
        pecas.MapPost("/{id:int}/ajustes", (EstoqueService s, int id, AjusteRequest req, ClaimsPrincipal user) =>
            s.AjustarAsync(id, req with { Usuario = user.NomeUsuario() })).RequireAuthorization(Politicas.Gestor);
        pecas.MapPost("/{id:int}/movimentacoes", (EstoqueService s, int id, MovimentacaoManualRequest req, ClaimsPrincipal user) =>
            s.MovimentarManualAsync(id, req with { Usuario = user.NomeUsuario() })).RequireAuthorization(Politicas.Gestor);

        api.MapGet("/movimentacoes", (EstoqueService s, int? pecaId, TipoMovimentacao? tipo, int? limite,
                DateTime? de, DateTime? ate, string? usuario) =>
            s.MovimentacoesAsync(pecaId, tipo, Math.Clamp(limite ?? 100, 1, 500), de, ate, usuario));
        api.MapGet("/movimentacoes/usuarios", (EstoqueService s) => s.UsuariosDoHistoricoAsync());

        // ---------- Vendas ----------
        var vendas = api.MapGroup("/vendas");
        vendas.MapGet("/", (VendaService s, StatusVenda? status, int? limite) =>
            s.ListarAsync(status, Math.Clamp(limite ?? 50, 1, 200)));
        vendas.MapGet("/{id:int}", (VendaService s, int id) => s.ObterAsync(id));
        vendas.MapPost("/", async (VendaService s, NovaVendaRequest req, ClaimsPrincipal user) =>
        {
            var venda = await s.CriarAsync(req with { Usuario = user.NomeUsuario() }, user.EhGestor());
            return Results.Created($"/api/vendas/{venda.Id}", venda);
        });
        vendas.MapPost("/{id:int}/finalizar", (VendaService s, int id, ClaimsPrincipal user) =>
            s.FinalizarAsync(id, user.NomeUsuario()));
        vendas.MapPost("/{id:int}/cancelar", (VendaService s, int id, CancelarOuDevolverVendaRequest? req, ClaimsPrincipal user) =>
            s.CancelarOuDevolverAsync(id, req?.Motivo, user.NomeUsuario(), user.EhGestor()));
        // Devolução parcial (só Gestor; checado no serviço, junto com as demais regras).
        vendas.MapPost("/{id:int}/devolucoes", (VendaService s, int id, DevolucaoRequest req, ClaimsPrincipal user) =>
            s.DevolverParcialAsync(id, req, user.NomeUsuario(), user.EhGestor()));

        // ---------- Reposição e compras (Gestor) ----------
        api.MapGet("/reposicao", (ReposicaoService s) => s.CalcularAsync()).RequireAuthorization(Politicas.Gestor);

        var compras = api.MapGroup("/compras").RequireAuthorization(Politicas.Gestor);
        compras.MapGet("/", (ReposicaoService s, StatusCompra? status) => s.ListarPedidosAsync(status));
        compras.MapPost("/", (ReposicaoService s, NovoPedidoCompraRequest req, ClaimsPrincipal user) =>
            s.GerarPedidosAsync(req with { Usuario = user.NomeUsuario() }));
        compras.MapPost("/{id:int}/receber", (ReposicaoService s, int id, ReceberCompraRequest req, ClaimsPrincipal user) =>
            s.ReceberAsync(id, req with { Usuario = user.NomeUsuario() }));
        compras.MapPost("/{id:int}/cancelar", (ReposicaoService s, int id) => s.CancelarPedidoAsync(id));

        // ---------- Relatórios gerenciais (RF10, Gestor) ----------
        api.MapGet("/relatorios", (RelatorioService s, DateTime? de, DateTime? ate) => s.GerarAsync(de, ate))
            .RequireAuthorization(Politicas.Gestor);

        // ---------- Clientes e Fornecedores (RF11) ----------
        var clientes = api.MapGroup("/clientes");
        clientes.MapGet("/", (CadastroParceiroService s, string? busca, bool? ativos) =>
            s.ListarClientesAsync(busca, ativos ?? false));
        clientes.MapPost("/", async (CadastroParceiroService s, ClienteRequest req, ClaimsPrincipal user) =>
        {
            var c = await s.CriarClienteAsync(req, user.EhGestor());
            return Results.Created($"/api/clientes/{c.Id}", c);
        });
        clientes.MapPut("/{id:int}", (CadastroParceiroService s, int id, ClienteRequest req, ClaimsPrincipal user) =>
            s.AtualizarClienteAsync(id, req, user.EhGestor()));

        var fornecedores = api.MapGroup("/fornecedores").RequireAuthorization(Politicas.Gestor);
        fornecedores.MapGet("/", (CadastroParceiroService s, string? busca, bool? ativos) =>
            s.ListarFornecedoresAsync(busca, ativos ?? false));
        fornecedores.MapPost("/", async (CadastroParceiroService s, FornecedorRequest req) =>
        {
            var f = await s.CriarFornecedorAsync(req);
            return Results.Created($"/api/fornecedores/{f.Id}", f);
        });
        fornecedores.MapPut("/{id:int}", (CadastroParceiroService s, int id, FornecedorRequest req) =>
            s.AtualizarFornecedorAsync(id, req));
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
