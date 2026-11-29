using AutoPecas.Api.Data;
using AutoPecas.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AutoPecas.Api.Services;

/// <summary>
/// Relatórios gerenciais (RF10): vendas por período, produtos de maior giro, de baixa rotatividade
/// e posição valorizada do estoque. Valores já descontam devoluções e cancelamentos.
/// </summary>
public class RelatorioService(AppDbContext db)
{
    public const int PeriodoMaximoDias = 366;
    private const int TamanhoRanking = 10;

    public async Task<RelatorioDto> GerarAsync(DateTime? deInformado, DateTime? ateInformado)
    {
        var hoje = DateTime.Today;
        var ate = (ateInformado ?? hoje).Date;
        var de = (deInformado ?? ate.AddDays(-29)).Date;
        if (de > ate) throw new RegraNegocioException("A data inicial deve ser anterior à final.");
        if ((ate - de).TotalDays >= PeriodoMaximoDias)
            throw new RegraNegocioException($"O período máximo do relatório é de {PeriodoMaximoDias} dias.");
        var fim = ate.AddDays(1);

        // Toda venda finalizada no período. As devolvidas por inteiro saem do faturamento e entram só na contagem.
        var vendas = await db.Vendas.AsNoTracking()
            .Include(v => v.Itens).ThenInclude(i => i.Peca)
            .Where(v => v.FinalizadaEm >= de && v.FinalizadaEm < fim)
            .ToListAsync();
        var validas = vendas.Where(v => v.Status == StatusVenda.Finalizada).ToList();

        var pecas = await db.Pecas.AsNoTracking().ToListAsync();

        return new RelatorioDto(
            de, ate,
            ResumoVendas(validas, vendas.Count(v => v.Status == StatusVenda.Devolvida), de, ate),
            MaiorGiro(validas, pecas),
            BaixaRotatividade(validas, pecas, hoje),
            EstoqueValorizado(pecas));
    }

    private static ResumoVendasDto ResumoVendas(List<Venda> vendas, int devolvidas, DateTime de, DateTime ate)
    {
        var liquido = vendas.Sum(v => v.TotalLiquido);
        var custo = vendas.SelectMany(v => v.Itens).Sum(i => i.QuantidadeLiquida * i.CustoUnitario);
        var lucro = liquido - custo;
        var comFaturamento = vendas.Count(v => v.TotalLiquido > 0);

        var porDia = Enumerable.Range(0, (int)(ate - de).TotalDays + 1)
            .Select(i => de.AddDays(i))
            .Select(dia =>
            {
                var doDia = vendas.Where(v => v.FinalizadaEm!.Value.Date == dia).ToList();
                return new SerieDiaDto(dia, doDia.Sum(v => v.TotalLiquido), doDia.Sum(v => v.Itens.Sum(i => i.QuantidadeLiquida)));
            })
            .ToList();

        static List<AgrupamentoDto> Agrupar(IEnumerable<Venda> vs, Func<Venda, string> chave) => vs
            .GroupBy(chave)
            .Select(g => new AgrupamentoDto(g.Key, g.Count(), g.Sum(v => v.TotalLiquido)))
            .OrderByDescending(a => a.Valor)
            .ToList();

        return new ResumoVendasDto(
            vendas.Count,
            vendas.Sum(v => v.Subtotal),
            vendas.Sum(v => v.Desconto),
            vendas.Sum(v => v.ValorDevolvido),
            liquido,
            custo,
            lucro,
            liquido > 0 ? Math.Round(lucro / liquido * 100, 1) : 0,
            comFaturamento > 0 ? Math.Round(liquido / comFaturamento, 2) : 0,
            devolvidas,
            porDia,
            Agrupar(vendas, v => v.FormaPagamento),
            Agrupar(vendas, v => v.Vendedor));
    }

    private static Dictionary<int, (int Quantidade, decimal Receita)> VendidasPorPeca(List<Venda> vendas) => vendas
        .SelectMany(v => v.Itens.Select(i => (Item: i, Venda: v)))
        .GroupBy(x => x.Item.PecaId)
        .ToDictionary(
            g => g.Key,
            g => (g.Sum(x => x.Item.QuantidadeLiquida), g.Sum(x => x.Venda.ValorDe(x.Item, x.Item.QuantidadeLiquida))));

    private static List<GiroPecaDto> MaiorGiro(List<Venda> vendas, List<Peca> pecas)
    {
        var vendidas = VendidasPorPeca(vendas);
        return pecas
            .Where(p => vendidas.GetValueOrDefault(p.Id).Quantidade > 0)
            .Select(p => Giro(p, vendidas.GetValueOrDefault(p.Id), null))
            .OrderByDescending(g => g.Vendidas).ThenByDescending(g => g.Receita)
            .Take(TamanhoRanking)
            .ToList();
    }

    /// <summary>Peças ativas com saldo que menos venderam no período; empate desempata pelo capital parado.</summary>
    private static List<GiroPecaDto> BaixaRotatividade(List<Venda> vendas, List<Peca> pecas, DateTime hoje)
    {
        var vendidas = VendidasPorPeca(vendas);
        return pecas
            .Where(p => p.Ativo && p.Saldo > 0)
            .Select(p => Giro(p, vendidas.GetValueOrDefault(p.Id),
                (int)(hoje - (p.UltimaVenda ?? p.CadastradaEm).Date).TotalDays))
            .OrderBy(g => g.Vendidas).ThenByDescending(g => g.ValorEmEstoque)
            .Take(TamanhoRanking)
            .ToList();
    }

    private static GiroPecaDto Giro(Peca p, (int Quantidade, decimal Receita) vendidas, int? diasSemVenda) => new(
        p.Id, p.Codigo, p.Descricao, p.Categoria, vendidas.Quantidade, vendidas.Receita, p.Saldo,
        p.Saldo * p.CustoMedio, diasSemVenda);

    private static List<CategoriaEstoqueDto> EstoqueValorizado(List<Peca> pecas) => pecas
        .Where(p => p.Saldo > 0)
        .GroupBy(p => p.Categoria.Split('›')[0].Trim() is { Length: > 0 } c ? c : "Sem categoria")
        .Select(g => new CategoriaEstoqueDto(
            g.Key, g.Count(), g.Sum(p => p.Saldo), g.Sum(p => p.Saldo * p.CustoMedio), g.Sum(p => p.Saldo * p.PrecoVenda)))
        .OrderByDescending(c => c.ValorCusto)
        .ToList();
}
