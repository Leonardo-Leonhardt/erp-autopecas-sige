using AutoPecas.Api.Data;
using AutoPecas.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AutoPecas.Api.Services;

/// <summary>
/// Processamento de vendas integrado ao estoque:
/// orçamento salvo → reserva temporária das peças (RF04); venda finalizada → baixa automática do saldo (RF06);
/// cancelamento/devolução → estorno automático das reservas ou do saldo físico, com justificativa (RF07).
/// </summary>
public class VendaService(AppDbContext db, RegrasVenda? regras = null)
{
    /// <summary>Desconto máximo que um vendedor concede sem o gestor (ou o desconto padrão do cliente, se maior).</summary>
    public const decimal DescontoMaximoVendedor = 10m;

    public const decimal DescontoMaximoGestor = 50m;

    private readonly RegrasVenda regras = regras ?? new RegrasVenda();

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

    /// <param name="gestor">Se quem vende é Gestor (define o limite de desconto).</param>
    public async Task<VendaDto> CriarAsync(NovaVendaRequest req, bool gestor = false)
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

        // RF05: desconto informado na venda; sem informar, vale o desconto padrão do cliente.
        var desconto = ValidarDesconto(req.DescontoPercentual ?? cliente?.DescontoPercentual ?? 0, cliente, gestor);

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
            ReservaExpiraEm = req.Finalizar ? null : agora.AddHours(regras.ValidadeReservaHoras),
            DescontoPercentual = desconto,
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
        if (venda.ReservaExpiraEm <= agora)
        {
            // A reserva venceu: libera as peças (gravando isso) e avisa; o vendedor precisa refazer a venda.
            Expirar(venda, agora);
            await db.SaveChangesAsync();
            throw new RegraNegocioException(
                $"O orçamento #{id} expirou em {venda.ReservaExpiraEm:dd/MM HH:mm} e a reserva foi liberada. Faça uma nova venda.");
        }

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
    /// Cancela um orçamento em aberto (liberando reservas) ou devolve tudo o que ainda não foi devolvido
    /// de uma venda finalizada, estornando ao saldo físico. Venda finalizada: só o Gestor, com justificativa.
    /// </summary>
    public async Task<VendaDto> CancelarOuDevolverAsync(int id, string? motivo, string? usuarioInformado, bool gestor = true)
    {
        var venda = await CarregarParaAlterar(id);
        var agora = DateTime.Now;
        var usuario = Usuario(usuarioInformado);
        var justificativa = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();

        if (venda.Status == StatusVenda.Orcamento)
        {
            LiberarReservas(venda, usuario, agora, justificativa);
            venda.Status = StatusVenda.Cancelada;
            venda.CanceladaOuDevolvidaEm = agora;
            venda.MotivoCancelamentoDevolucao = justificativa;
        }
        else if (venda.Status == StatusVenda.Finalizada)
        {
            ExigirGestor(gestor, "cancelar ou devolver uma venda já finalizada");
            if (justificativa is null)
                throw new RegraNegocioException("Informe a justificativa da devolução/cancelamento da venda.");

            var restantes = venda.Itens.Where(i => i.QuantidadeLiquida > 0)
                .Select(i => new ItemVendaRequest(i.PecaId, i.QuantidadeLiquida)).ToList();
            Devolver(venda, restantes, justificativa, usuario, agora);
        }
        else
        {
            throw new RegraNegocioException("Esta venda já foi cancelada ou devolvida.");
        }

        await db.SaveChangesAsync();
        return await ObterAsync(id);
    }

    /// <summary>Devolução parcial (alguns itens ou unidades) de uma venda finalizada. Só o Gestor.</summary>
    public async Task<VendaDto> DevolverParcialAsync(int id, DevolucaoRequest req, string? usuarioInformado, bool gestor = true)
    {
        ExigirGestor(gestor, "registrar devoluções");
        var justificativa = string.IsNullOrWhiteSpace(req.Motivo)
            ? throw new RegraNegocioException("Informe o motivo da devolução.")
            : req.Motivo.Trim();

        var venda = await CarregarParaAlterar(id);
        if (venda.Status != StatusVenda.Finalizada)
            throw new RegraNegocioException("Só é possível devolver itens de uma venda finalizada.");

        var itens = (req.Itens ?? []).Where(i => i.Quantidade > 0)
            .GroupBy(i => i.PecaId).Select(g => new ItemVendaRequest(g.Key, g.Sum(i => i.Quantidade))).ToList();
        if (itens.Count == 0) throw new RegraNegocioException("Informe ao menos um item a devolver.");

        Devolver(venda, itens, justificativa, Usuario(usuarioInformado), DateTime.Now);
        await db.SaveChangesAsync();
        return await ObterAsync(id);
    }

    /// <summary>
    /// Libera as reservas de orçamentos vencidos (RF04: a reserva é temporária). Chamado a cada minuto
    /// pelo <see cref="ExpiracaoReservasService"/>. Retorna quantos orçamentos expiraram.
    /// </summary>
    public async Task<int> ExpirarReservasAsync()
    {
        var agora = DateTime.Now;
        var vencidos = await db.Vendas.Include(v => v.Cliente).Include(v => v.Itens).ThenInclude(i => i.Peca)
            .Where(v => v.Status == StatusVenda.Orcamento && v.ReservaExpiraEm <= agora)
            .ToListAsync();
        foreach (var venda in vencidos) Expirar(venda, agora);
        if (vencidos.Count > 0) await db.SaveChangesAsync();
        return vencidos.Count;
    }

    private void Devolver(Venda venda, List<ItemVendaRequest> itens, string motivo, string usuario, DateTime agora)
    {
        var devolucao = new Devolucao { Data = agora, Usuario = usuario, Motivo = motivo };
        foreach (var pedido in itens)
        {
            var item = venda.Itens.FirstOrDefault(i => i.PecaId == pedido.PecaId)
                       ?? throw new RegraNegocioException($"A peça {pedido.PecaId} não faz parte da venda #{venda.Id}.");
            if (pedido.Quantidade > item.QuantidadeLiquida)
                throw new RegraNegocioException(
                    $"{item.Peca!.Codigo}: só {item.QuantidadeLiquida} unidade(s) podem ser devolvidas nesta venda.");

            item.Peca!.EstornarDevolucao(pedido.Quantidade);
            item.QuantidadeDevolvida += pedido.Quantidade;
            var mov = Movimento(item.Peca, venda, TipoMovimentacao.Devolucao, pedido.Quantidade, usuario, agora);
            mov.Descricao = $"Devolução ({venda.Cliente?.Nome ?? "Consumidor final"}) · {motivo}";
            db.Movimentacoes.Add(mov);
            devolucao.Unidades += pedido.Quantidade;
            devolucao.Valor += venda.ValorDe(item, pedido.Quantidade);
        }

        // Devolveu tudo: a venda passa a "Devolvida" e o estorno fecha o total exato (sem sobra de arredondamento).
        if (venda.Itens.All(i => i.QuantidadeLiquida == 0))
        {
            devolucao.Valor = venda.Total - venda.ValorDevolvido;
            venda.Status = StatusVenda.Devolvida;
        }
        venda.ValorDevolvido += devolucao.Valor;
        venda.Devolucoes.Add(devolucao);
        venda.CanceladaOuDevolvidaEm = agora;
        venda.MotivoCancelamentoDevolucao = motivo;
    }

    private void Expirar(Venda venda, DateTime agora)
    {
        LiberarReservas(venda, "Sistema", agora, "Reserva expirada");
        venda.Status = StatusVenda.Cancelada;
        venda.CanceladaOuDevolvidaEm = agora;
        venda.MotivoCancelamentoDevolucao = $"Reserva expirada (validade de {regras.ValidadeReservaHoras} h)";
    }

    private void LiberarReservas(Venda venda, string usuario, DateTime agora, string? justificativa)
    {
        foreach (var item in venda.Itens)
        {
            item.Peca!.LiberarReserva(item.Quantidade);
            var mov = Movimento(item.Peca, venda, TipoMovimentacao.LiberacaoReserva, item.Quantidade, usuario, agora);
            if (justificativa is not null) mov.Descricao = $"{mov.Descricao} · {justificativa}";
            db.Movimentacoes.Add(mov);
        }
    }

    private static decimal ValidarDesconto(decimal percentual, Cliente? cliente, bool gestor)
    {
        if (percentual < 0) throw new RegraNegocioException("O desconto não pode ser negativo.");
        var limite = gestor ? DescontoMaximoGestor : Math.Max(DescontoMaximoVendedor, cliente?.DescontoPercentual ?? 0);
        if (percentual > limite)
            throw gestor
                ? new RegraNegocioException($"O desconto máximo permitido é {DescontoMaximoGestor}%.")
                : new RegraNegocioException(
                    $"Vendedores podem conceder até {limite}% de desconto. Acima disso, peça ao gestor.",
                    StatusCodes.Status403Forbidden);
        return Math.Round(percentual, 2);
    }

    private static void ExigirGestor(bool gestor, string operacao)
    {
        if (!gestor) throw new RegraNegocioException($"Somente o gestor pode {operacao}.", StatusCodes.Status403Forbidden);
    }

    private IQueryable<Venda> Consulta() =>
        db.Vendas.AsNoTracking().Include(v => v.Cliente).Include(v => v.Devolucoes)
            .Include(v => v.Itens).ThenInclude(i => i.Peca);

    private async Task<Venda> CarregarParaAlterar(int id) =>
        await db.Vendas.Include(v => v.Cliente).Include(v => v.Devolucoes).Include(v => v.Itens).ThenInclude(i => i.Peca)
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
        v.ReservaExpiraEm, v.ClienteId, v.Cliente?.Nome ?? "Consumidor final",
        v.Vendedor, v.FormaPagamento, v.Subtotal, v.DescontoPercentual, v.Desconto, v.Total,
        v.ValorDevolvido, v.TotalLiquido,
        v.Itens.Select(i => new ItemVendaDto(
            i.PecaId, i.Peca?.Codigo ?? "", i.Peca?.Descricao ?? "", i.Quantidade, i.QuantidadeDevolvida,
            i.PrecoUnitario, i.Quantidade * i.PrecoUnitario)).ToList(),
        v.Devolucoes.OrderBy(d => d.Data)
            .Select(d => new DevolucaoDto(d.Data, d.Usuario, d.Motivo, d.Unidades, d.Valor)).ToList());
}
