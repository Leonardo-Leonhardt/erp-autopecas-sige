using AutoPecas.Api.Data;
using AutoPecas.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AutoPecas.Api.Services;

/// <summary>
/// Processamento de vendas integrado ao estoque:
/// orçamento salvo → reserva as peças; venda finalizada → baixa automática do saldo;
/// cancelamento/devolução → estorno automático das reservas ou do saldo físico.
/// </summary>
public class VendaService(AppDbContext db)
{
    public async Task<List<VendaDto>> ListarAsync(StatusVenda? status, int limite)
    {
        var query = Consulta();
        if (status is not null) query = query.Where(v => v.Status == status);
        var vendas = await query.OrderByDescending(v => v.Id).Take(limite).ToListAsync();
        return vendas.Select(ParaDto).ToList();
    }

    public async Task<VendaDto> ObterAsync(int id) =>
        ParaDto(await Consulta().FirstOrDefaultAsync(v => v.Id == id)
                ?? throw RegraNegocioException.NaoEncontrado($"Venda #{id} não encontrada."));

    public async Task<VendaDto> CriarAsync(NovaVendaRequest req)
    {
        var itens = (req.Itens ?? [])
            .GroupBy(i => i.PecaId)
            .Select(g => (PecaId: g.Key, Quantidade: g.Sum(i => i.Quantidade)))
            .ToList();
        if (itens.Count == 0) throw new RegraNegocioException("A venda precisa de ao menos um item.");

        Cliente? cliente = null;
        if (req.ClienteId is int clienteId)
        {
            cliente = await db.Clientes.FindAsync(clienteId)
                      ?? throw RegraNegocioException.NaoEncontrado("Cliente não encontrado.");
            if (!cliente.Ativo)
                throw new RegraNegocioException("O cliente selecionado está inativo.");
        }

        var ids = itens.Select(i => i.PecaId).ToList();
        var pecas = await db.Pecas.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        var agora = DateTime.Now;
        var usuario = Usuario(req.Usuario);
        var venda = new Venda
        {
            Cliente = cliente,
            Status = req.Finalizar ? StatusVenda.Finalizada : StatusVenda.Orcamento,
            FormaPagamento = string.IsNullOrWhiteSpace(req.FormaPagamento) ? "Dinheiro" : req.FormaPagamento,
            Vendedor = usuario,
            CriadaEm = agora,
            FinalizadaEm = req.Finalizar ? agora : null,
            DescontoPercentual = cliente?.DescontoPercentual ?? 0,
        };

        foreach (var (pecaId, quantidade) in itens)
        {
            var peca = pecas.GetValueOrDefault(pecaId)
                       ?? throw RegraNegocioException.NaoEncontrado($"Peça {pecaId} não encontrada.");

            venda.Itens.Add(new ItemVenda
            {
                Peca = peca, Quantidade = quantidade, PrecoUnitario = peca.PrecoVenda, CustoUnitario = peca.CustoMedio,
            });

            if (req.Finalizar)
            {
                peca.BaixarDireto(quantidade, agora);
                db.Movimentacoes.Add(Movimento(peca, venda, TipoMovimentacao.Saida, -quantidade, usuario, agora));
            }
            else
            {
                peca.Reservar(quantidade);
                db.Movimentacoes.Add(Movimento(peca, venda, TipoMovimentacao.Reserva, quantidade, usuario, agora));
            }
        }

        venda.CalcularTotais();
        db.Vendas.Add(venda);
        // Um único SaveChanges: venda, itens, saldo e histórico são gravados na mesma transação.
        await db.SaveChangesAsync();
        return await ObterAsync(venda.Id);
    }

    public async Task<VendaDto> FinalizarAsync(int id, string? usuarioInformado)
    {
        var venda = await CarregarParaAlterar(id);
        if (venda.Status != StatusVenda.Orcamento)
            throw new RegraNegocioException($"Venda #{id} não é um orçamento em aberto.");

        var agora = DateTime.Now;
        var usuario = Usuario(usuarioInformado);
        foreach (var item in venda.Itens)
        {
            item.Peca!.BaixarReservado(item.Quantidade, agora);
            db.Movimentacoes.Add(Movimento(item.Peca, venda, TipoMovimentacao.Saida, -item.Quantidade, usuario, agora));
        }
        venda.Status = StatusVenda.Finalizada;
        venda.FinalizadaEm = agora;

        await db.SaveChangesAsync();
        return await ObterAsync(id);
    }

    /// <summary>
    /// Cancela um orçamento em aberto (liberando reservas) ou registra a devolução/cancelamento
    /// de uma venda finalizada (estornando automaticamente os itens ao saldo físico de estoque).
    /// </summary>
    public async Task<VendaDto> CancelarOuDevolverAsync(int id, string? motivo, string? usuarioInformado)
    {
        var venda = await CarregarParaAlterar(id);
        var agora = DateTime.Now;
        var usuario = Usuario(usuarioInformado);
        var justificativa = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();

        if (venda.Status == StatusVenda.Orcamento)
        {
            foreach (var item in venda.Itens)
            {
                item.Peca!.LiberarReserva(item.Quantidade);
                var mov = Movimento(item.Peca, venda, TipoMovimentacao.LiberacaoReserva, item.Quantidade, usuario, agora);
                if (justificativa is not null) mov.Descricao = $"{mov.Descricao} · {justificativa}";
                db.Movimentacoes.Add(mov);
            }
            venda.Status = StatusVenda.Cancelada;
            venda.CanceladaOuDevolvidaEm = agora;
            venda.MotivoCancelamentoDevolucao = justificativa;
        }
        else if (venda.Status == StatusVenda.Finalizada)
        {
            if (justificativa is null)
                throw new RegraNegocioException("Informe a justificativa da devolução/cancelamento da venda.");

            foreach (var item in venda.Itens)
            {
                item.Peca!.EstornarDevolucao(item.Quantidade);
                var mov = Movimento(item.Peca, venda, TipoMovimentacao.Devolucao, item.Quantidade, usuario, agora);
                mov.Descricao = $"Devolução ({venda.Cliente?.Nome ?? "Consumidor final"}) · {justificativa}";
                db.Movimentacoes.Add(mov);
            }
            venda.Status = StatusVenda.Devolvida;
            venda.CanceladaOuDevolvidaEm = agora;
            venda.MotivoCancelamentoDevolucao = justificativa;
        }
        else
        {
            throw new RegraNegocioException("Esta venda já foi cancelada ou devolvida.");
        }

        await db.SaveChangesAsync();
        return await ObterAsync(id);
    }

    private IQueryable<Venda> Consulta() =>
        db.Vendas.AsNoTracking().Include(v => v.Cliente).Include(v => v.Itens).ThenInclude(i => i.Peca);

    private async Task<Venda> CarregarParaAlterar(int id) =>
        await db.Vendas.Include(v => v.Cliente).Include(v => v.Itens).ThenInclude(i => i.Peca)
            .FirstOrDefaultAsync(v => v.Id == id)
        ?? throw RegraNegocioException.NaoEncontrado($"Venda #{id} não encontrada.");

    private static Movimentacao Movimento(
        Peca peca, Venda venda, TipoMovimentacao tipo, int quantidade, string usuario, DateTime quando) => new()
    {
        Peca = peca,
        Venda = venda,
        Tipo = tipo,
        Quantidade = quantidade,
        SaldoApos = peca.Saldo,
        Descricao = venda.Cliente?.Nome ?? "Consumidor final",
        Usuario = usuario,
        Data = quando,
    };

    internal static string Usuario(string? usuario) => string.IsNullOrWhiteSpace(usuario) ? "Sistema" : usuario.Trim();

    internal static VendaDto ParaDto(Venda v) => new(
        v.Id, v.Status, v.CriadaEm, v.FinalizadaEm, v.CanceladaOuDevolvidaEm, v.MotivoCancelamentoDevolucao,
        v.ClienteId, v.Cliente?.Nome ?? "Consumidor final",
        v.Vendedor, v.FormaPagamento, v.Subtotal, v.Desconto, v.Total,
        v.Itens.Select(i => new ItemVendaDto(
            i.PecaId, i.Peca?.Codigo ?? "", i.Peca?.Descricao ?? "", i.Quantidade, i.PrecoUnitario,
            i.Quantidade * i.PrecoUnitario)).ToList());
}
