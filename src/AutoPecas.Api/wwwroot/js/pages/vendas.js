// Vendas e orçamentos: finaliza orçamentos, cancela reservas ou registra devolução de vendas concluídas.
import { api } from '../api.js';
import { dataHora, esc, formularioModal, moeda, tag, toast, STATUS_VENDA } from '../ui.js';

const FILTROS = [
  ['', 'Todas'],
  ['Orcamento', 'Orçamentos em aberto'],
  ['Finalizada', 'Finalizadas'],
  ['Devolvida', 'Devolvidas'],
  ['Cancelada', 'Canceladas'],
];

export async function render(ctx) {
  const filtro = ctx.query.get('status') ?? '';
  ctx.cabecalho({
    titulo: 'Vendas e orçamentos',
    crumb: 'orçamentos reservam peças; devoluções estornam automaticamente ao estoque',
    acoes: '<a class="btn primary" href="#/venda">+ Nova venda</a>',
  });

  const vendas = await api.get('/vendas', { status: filtro, limite: 100 });
  if (!ctx.ativa()) return;

  ctx.view.innerHTML = `
    <div class="chips">
      ${FILTROS.map(([valor, rotulo]) => `<a class="chip ${valor === filtro ? 'on' : ''}" href="#/vendas${valor ? `?status=${valor}` : ''}">${rotulo}</a>`).join('')}
    </div>
    <div class="card flush"><div class="tabela"><table>
      <tr><th>Venda</th><th>Data</th><th>Cliente</th><th>Itens</th><th>Vendedor</th><th>Pagamento</th><th class="num">Total</th><th>Situação</th><th></th></tr>
      ${vendas.length === 0 ? '<tr><td colspan="9" class="vazio">Nenhuma venda encontrada.</td></tr>' : vendas.map((v) => `
        <tr>
          <td class="mono">#${v.id}</td>
          <td class="muted" style="white-space:nowrap">${dataHora(v.finalizadaEm ?? v.criadaEm)}</td>
          <td>${esc(v.cliente)}</td>
          <td>${v.itens.map((i) => `<a href="#/estoque/${i.pecaId}">${esc(i.descricao)}</a>${i.quantidade > 1 ? ` ×${i.quantidade}` : ''}`).join(', ')}</td>
          <td>${esc(v.vendedor)}</td>
          <td>${esc(v.formaPagamento)}</td>
          <td class="num">${moeda(v.total)}</td>
          <td>
            ${tag(STATUS_VENDA, v.status)}
            ${v.motivoCancelamentoDevolucao ? `<div class="muted" style="max-width:220px;white-space:normal;margin-top:4px">${esc(v.motivoCancelamentoDevolucao)}</div>` : ''}
          </td>
          <td style="white-space:nowrap">
            ${v.status === 'Orcamento' ? `
              <button class="btn sm ok" data-finalizar="${v.id}">Finalizar</button>
              <button class="btn sm danger" data-cancelar="${v.id}">Cancelar</button>` : ''}
            ${v.status === 'Finalizada' ? `
              <button class="btn sm danger" data-devolver="${v.id}">Devolver</button>` : ''}
          </td>
        </tr>`).join('')}
    </table></div></div>`;

  ctx.view.addEventListener('click', async (e) => {
    const botao = e.target.closest('[data-finalizar], [data-cancelar], [data-devolver]');
    if (!botao) return;
    const { finalizar, cancelar, devolver } = botao.dataset;
    try {
      if (finalizar) {
        botao.disabled = true;
        await api.post(`/vendas/${finalizar}/finalizar`);
        toast(`Venda #${finalizar} finalizada · estoque baixado`, 'ok');
        ctx.recarregar();
      } else if (cancelar) {
        botao.disabled = true;
        await api.post(`/vendas/${cancelar}/cancelar`, {});
        toast(`Orçamento #${cancelar} cancelado · reserva liberada`);
        ctx.recarregar();
      } else if (devolver) {
        const venda = vendas.find((x) => x.id === Number(devolver));
        const ok = await formularioModal({
          titulo: `Devolver venda #${venda.id}`,
          confirmar: 'Confirmar devolução e estornar estoque',
          corpo: `
            <p class="muted">Os itens (${venda.itens.map((i) => `${esc(i.codigo)} ×${i.quantidade}`).join(', ')}) voltarão automaticamente para o saldo disponível do estoque.</p>
            <div class="field"><label for="d-motivo">Motivo da devolução *</label>
              <input class="input" id="d-motivo" name="motivo" required placeholder="Ex.: Peça incompatível com o veículo, desistência do cliente…"></div>`,
          aoConfirmar: (dados) => api.post(`/vendas/${venda.id}/cancelar`, { motivo: dados.motivo }),
        });
        if (ok) {
          toast(`Venda #${venda.id} devolvida · itens estornados ao estoque`, 'ok');
          ctx.recarregar();
        }
      }
    } catch (erro) {
      toast(erro.message, 'erro');
      botao.disabled = false;
    }
  });
}
