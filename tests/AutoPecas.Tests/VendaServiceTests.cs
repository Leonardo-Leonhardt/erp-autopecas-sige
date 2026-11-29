using AutoPecas.Api.Data;
using AutoPecas.Api.Domain;
using AutoPecas.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace AutoPecas.Tests;

/// <summary>Integração vendas ↔ estoque: baixa automática, reserva temporária, desconto, cancelamento e devolução.</summary>
public class VendaServiceTests
{
    private const bool Vendedor = false;
    private const bool Gestor = true;

    private readonly AppDbContext db;
    private readonly Peca peca;
    private readonly VendaService vendas;

    public VendaServiceTests()
    {
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        peca = new Peca
        {
            Codigo = "FO-01", Descricao = "Filtro de óleo", EstoqueMinimo = 2, EstoqueMaximo = 30, PrecoVenda = 100m,
            CadastradaEm = DateTime.Now,
        };
        peca.ReceberEntrada(10, 40m);
        db.Pecas.Add(peca);
        db.SaveChanges();
        vendas = new VendaService(db);
    }

    private Task<VendaDto> Vender(int quantidade, bool finalizar = true, decimal? desconto = null, bool gestor = Vendedor,
        VendaService? servico = null) =>
        (servico ?? vendas).CriarAsync(new NovaVendaRequest(
            null, "PIX", "Juliana S.", [new ItemVendaRequest(peca.Id, quantidade)], finalizar, desconto), gestor);

    [Fact]
    public async Task Venda_finalizada_baixa_o_estoque_e_registra_movimentacao()
    {
        var venda = await Vender(3);

        Assert.Equal(StatusVenda.Finalizada, venda.Status);
        Assert.Equal(7, peca.Saldo);
        var mov = await db.Movimentacoes.SingleAsync();
        Assert.Equal(TipoMovimentacao.Saida, mov.Tipo);
        Assert.Equal(-3, mov.Quantidade);
        Assert.Equal("Juliana S.", mov.Usuario);
    }

    [Fact]
    public async Task Orcamento_reserva_e_cancelamento_libera()
    {
        var orcamento = await Vender(4, finalizar: false);
        Assert.Equal(6, peca.Disponivel);
        Assert.Equal(10, peca.Saldo);
        Assert.NotNull(orcamento.ReservaExpiraEm);

        await vendas.CancelarOuDevolverAsync(orcamento.Id, null, "Juliana S.", Vendedor);
        Assert.Equal(10, peca.Disponivel);
    }

    [Fact]
    public async Task Orcamento_vencido_libera_a_reserva_automaticamente()
    {
        var semValidade = new VendaService(db, new RegrasVenda { ValidadeReservaHoras = 0 });
        var orcamento = await Vender(4, finalizar: false, servico: semValidade);
        Assert.Equal(6, peca.Disponivel);

        Assert.Equal(1, await semValidade.ExpirarReservasAsync());

        Assert.Equal(10, peca.Disponivel);
        var venda = await semValidade.ObterAsync(orcamento.Id);
        Assert.Equal(StatusVenda.Cancelada, venda.Status);
        Assert.Contains("expirada", venda.MotivoCancelamentoDevolucao);
    }

    [Fact]
    public async Task Orcamento_dentro_da_validade_continua_reservado()
    {
        await Vender(4, finalizar: false);
        Assert.Equal(0, await vendas.ExpirarReservasAsync());
        Assert.Equal(6, peca.Disponivel);
    }

    [Fact]
    public async Task Nao_finaliza_orcamento_vencido()
    {
        var semValidade = new VendaService(db, new RegrasVenda { ValidadeReservaHoras = 0 });
        var orcamento = await Vender(2, finalizar: false, servico: semValidade);

        var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => semValidade.FinalizarAsync(orcamento.Id, "Juliana S."));
        Assert.Contains("expirou", erro.Message);
        Assert.Equal(10, peca.Saldo);
        Assert.Equal(10, peca.Disponivel);
    }

    [Fact]
    public async Task Calcula_subtotal_desconto_e_total()
    {
        var venda = await Vender(2, desconto: 10);
        Assert.Equal(200m, venda.Subtotal);
        Assert.Equal(20m, venda.Desconto);
        Assert.Equal(180m, venda.Total);
    }

    [Fact]
    public async Task Vendedor_nao_concede_desconto_acima_do_limite()
    {
        var erro = await Assert.ThrowsAsync<RegraNegocioException>(() => Vender(1, desconto: 15));
        Assert.Equal(403, erro.StatusCode);
        Assert.Equal(10, peca.Saldo); // nada foi baixado

        var venda = await Vender(1, desconto: 15, gestor: Gestor);
        Assert.Equal(15m, venda.DescontoPercentual);
    }

    [Fact]
    public async Task Peca_inativa_nao_pode_ser_vendida()
    {
        peca.Inativar();
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<RegraNegocioException>(() => Vender(1));
    }

    [Fact]
    public async Task Somente_gestor_devolve_venda_finalizada_e_o_estoque_volta()
    {
        var venda = await Vender(3);

        var erro = await Assert.ThrowsAsync<RegraNegocioException>(() =>
            vendas.CancelarOuDevolverAsync(venda.Id, "desistiu", "Juliana S.", Vendedor));
        Assert.Equal(403, erro.StatusCode);
        await Assert.ThrowsAsync<RegraNegocioException>(() =>
            vendas.CancelarOuDevolverAsync(venda.Id, " ", "Roberto G.", Gestor)); // justificativa obrigatória

        var devolvida = await vendas.CancelarOuDevolverAsync(venda.Id, "desistiu", "Roberto G.", Gestor);
        Assert.Equal(StatusVenda.Devolvida, devolvida.Status);
        Assert.Equal(0m, devolvida.TotalLiquido);
        Assert.Equal(10, peca.Saldo);
    }

    [Fact]
    public async Task Devolucao_parcial_estorna_itens_e_valor_e_a_total_marca_devolvida()
    {
        var venda = await Vender(3, desconto: 10); // total 270

        var parcial = await vendas.DevolverParcialAsync(venda.Id,
            new DevolucaoRequest([new ItemVendaRequest(peca.Id, 1)], "peça errada"), "Roberto G.", Gestor);
        Assert.Equal(StatusVenda.Finalizada, parcial.Status);
        Assert.Equal(90m, parcial.ValorDevolvido);
        Assert.Equal(180m, parcial.TotalLiquido);
        Assert.Equal(8, peca.Saldo);

        await Assert.ThrowsAsync<RegraNegocioException>(() => vendas.DevolverParcialAsync(venda.Id,
            new DevolucaoRequest([new ItemVendaRequest(peca.Id, 3)], "excesso"), "Roberto G.", Gestor));
        await Assert.ThrowsAsync<RegraNegocioException>(() => vendas.DevolverParcialAsync(venda.Id,
            new DevolucaoRequest([new ItemVendaRequest(peca.Id, 1)], "vendedor"), "Juliana S.", Vendedor));

        var total = await vendas.DevolverParcialAsync(venda.Id,
            new DevolucaoRequest([new ItemVendaRequest(peca.Id, 2)], "defeito"), "Roberto G.", Gestor);
        Assert.Equal(StatusVenda.Devolvida, total.Status);
        Assert.Equal(0m, total.TotalLiquido);
        Assert.Equal(10, peca.Saldo);
        Assert.Equal(2, total.Devolucoes.Count);
    }
}
