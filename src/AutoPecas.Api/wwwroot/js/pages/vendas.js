// Vendas e orçamentos: finaliza orçamentos, cancela reservas ou registra devolução (total ou parcial) de vendas
// concluídas. Devolução e cancelamento de venda finalizada são exclusivos do Gestor (RF01/RF07).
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
    crumb: 'orçamentos reservam peças por tempo limitado; devoluções estornam automaticamente ao estoque',
    acoes: '<a class="btn primary" href="#/venda">+ Nova venda</a>',
  });

  const vendas = await api.get('/vendas', { status: filtro, limite: 100 });
  if (!ctx.ativa()) return;
  const porId = new Map(vendas.map((v) => [v.id, v]));

  ctx.view.innerHTML = `
    <div class="chips">
      ${FILTROS.map(([valor, rotulo]) => `<a class="chip ${valor === filtro ? 'on' : ''}" href="#/vendas${valor ? `?status=${valor}` : ''}">${rotulo}</a>`).join('')}
    </div>
    <div class="card flush"><div class="tabela"><table>
      <tr><th>Venda</th><th>Data</th><th>Cliente</th><th>Itens</th><th>Vendedor</th><th>Pagamento</th><th class="num">Total</th><th>Situação</th><th></th></tr>
      ${vendas.length === 0 ? '<tr><td colspan="9" class="vazio">Nenhuma venda encontrada.</td></tr>' : vendas.map((v) => `
        <tr>
          <td><button class="btn link mono" data-acao="detalhe" data-id="${v.id}" title="Ver detalhes">#${v.id}</button></td>
          <td class="muted" style="white-space:nowrap">${dataHora(v.finalizadaEm ?? v.criadaEm)}</td>
          <td>${esc(v.cliente)}</td>
          <td>${v.itens.map((i) => `<a href="#/estoque/${i.pecaId}">${esc(i.descricao)}</a>${i.quantidade > 1 ? ` ×${i.quantidade}` : ''}${i.quantidadeDevolvida ? ` <span class="muted">(${i.quantidadeDevolvida} dev.)</span>` : ''}`).join(', ')}</td>
          <td>${esc(v.vendedor)}</td>
          <td>${esc(v.formaPagamento)}</td>
          <td class="num">${v.valorDevolvido > 0
            ? `<s class="muted">${moeda(v.total)}</s><br><b>${moeda(v.totalLiquido)}</b>`
            : moeda(v.total)}</td>
          <td>
            ${tag(STATUS_VENDA, v.status)}
            ${v.status === 'Finalizada' && v.valorDevolvido > 0 ? '<span class="tag t-info">devolução parcial</span>' : ''}
            ${v.status === 'Orcamento' && v.reservaExpiraEm ? `<div class="muted" style="margin-top:4px">reserva até ${dataHora(v.reservaExpiraEm)}</div>` : ''}
            ${v.motivoCancelamentoDevolucao ? `<div class="muted" style="max-width:220px;white-space:normal;margin-top:4px">${esc(v.motivoCancelamentoDevolucao)}</div>` : ''}
          </td>
          <td style="white-space:nowrap">${botoes(v, ctx.ehGestor)}</td>
        </tr>`).join('')}
    </table></div></div>
    ${ctx.ehGestor ? '' : '<p class="muted">Devoluções e cancelamento de vendas finalizadas são feitos pelo gestor.</p>'}`;

  const acoes = {
    detalhe: (v) => detalhes(v),

    finalizar: async (v) => {
      await api.post(`/vendas/${v.id}/finalizar`);
      toast(`Venda #${v.id} finalizada · estoque baixado`, 'ok');
      return true;
    },

    cancelar: async (v) => {
      await api.post(`/vendas/${v.id}/cancelar`, {});
      toast(`Orçamento #${v.id} cancelado · reserva liberada`);
      return true;
    },

    // Devolve tudo o que ainda não foi devolvido (cancelamento da venda).
    devolverTudo: async (v) => {
      const ok = await formularioModal({
        titulo: `Devolver venda #${v.id} por inteiro`,
        confirmar: 'Confirmar devolução e estornar estoque',
        corpo: `
          <p class="muted">Os itens (${v.itens.filter((i) => i.quantidade > i.quantidadeDevolvida).map((i) => `${esc(i.codigo)} ×${i.quantidade - i.quantidadeDevolvida}`).join(', ')})
            voltam para o estoque, e o valor de <b>${moeda(v.totalLiquido)}</b> deve ser estornado ao cliente (${esc(v.formaPagamento)}).</p>
          <div class="field"><label for="d-motivo">Motivo da devolução *</label>
            <input class="input" id="d-motivo" name="motivo" required placeholder="Ex.: Peça incompatível com o veículo, desistência do cliente…"></div>`,
        aoConfirmar: (dados) => api.post(`/vendas/${v.id}/cancelar`, { motivo: dados.motivo }),
      });
      if (ok) toast(`Venda #${v.id} devolvida · itens estornados ao estoque`, 'ok');
      return ok;
    },

    // Devolução parcial: o gestor escolhe quantas unidades de cada peça voltam.
    devolverParte: async (v) => {
      const itens = v.itens.filter((i) => i.quantidade - i.quantidadeDevolvida > 0);
      const ok = await formularioModal({
        titulo: `Devolução parcial · venda #${v.id}`,
        confirmar: 'Registrar devolução',
        corpo: `
          <p class="muted">Informe quantas unidades de cada peça estão voltando. Elas retornam ao estoque na hora.</p>
          <div class="tabela"><table>
            <tr><th>Peça</th><th class="num">Vendidas</th><th class="num">Devolver</th></tr>
            ${itens.map((i) => `<tr>
              <td>${esc(i.descricao)}<div class="muted mono">${esc(i.codigo)}</div></td>
              <td class="num">${i.quantidade - i.quantidadeDevolvida}</td>
              <td class="num"><input class="input" style="width:72px;min-height:32px;text-align:right" type="number" min="0"
                max="${i.quantidade - i.quantidadeDevolvida}" value="0" name="peca-${i.pecaId}" aria-label="Devolver ${esc(i.codigo)}"></td>
            </tr>`).join('')}
          </table></div>
          <div class="field"><label for="p-motivo">Motivo da devolução *</label>
            <input class="input" id="p-motivo" name="motivo" required placeholder="Peça errada, defeito, não serviu no veículo…"></div>`,
        aoConfirmar: (d) => api.post(`/vendas/${v.id}/devolucoes`, {
          motivo: d.motivo,
          itens: Object.entries(d).filter(([k, q]) => k.startsWith('peca-') && Number(q) > 0)
            .map(([k, q]) => ({ pecaId: Number(k.slice(5)), quantidade: Number(q) })),
        }),
      });
      if (ok) toast(`Devolução registrada · ${moeda(ok.devolucoes.at(-1).valor)} a estornar`, 'ok');
      return ok;
    },
  };

  ctx.view.addEventListener('click', async (e) => {
    const botao = e.target.closest('[data-acao]');
    if (!botao) return;
    const venda = porId.get(Number(botao.dataset.id));
    botao.disabled = true;
    try {
      if (await acoes[botao.dataset.acao](venda)) ctx.recarregar();
    } catch (erro) {
      toast(erro.message, 'erro');
    } finally {
      botao.disabled = false;
    }
  });
}

function botoes(v, gestor) {
  const b = (acao, rotulo, classe = '') => `<button class="btn sm ${classe}" data-acao="${acao}" data-id="${v.id}">${rotulo}</button>`;
  if (v.status === 'Orcamento') return `${b('finalizar', 'Finalizar', 'ok')} ${b('cancelar', 'Cancelar', 'danger')}`;
  if (v.status === 'Finalizada' && gestor) return `${b('devolverParte', 'Devolução parcial')} ${b('devolverTudo', 'Devolver tudo', 'danger')}`;
  return '';
}

function detalhes(v) {
  return formularioModal({
    titulo: `Venda #${v.id}`,
    confirmar: 'Fechar',
    rotuloCancelar: null,
    corpo: `
      <div class="grid2">
        <div class="field"><span>Situação</span><div>${tag(STATUS_VENDA, v.status)}</div></div>
        <div class="field"><span>Data</span><div>${dataHora(v.finalizadaEm ?? v.criadaEm)}${v.status === 'Orcamento' && v.reservaExpiraEm ? `<div class="muted">reserva até ${dataHora(v.reservaExpiraEm)}</div>` : ''}</div></div>
        <div class="field"><span>Cliente</span><div>${esc(v.cliente)}</div></div>
        <div class="field"><span>Vendedor · pagamento</span><div>${esc(v.vendedor)} · ${esc(v.formaPagamento)}</div></div>
      </div>
      <div class="tabela"><table>
        <tr><th>Peça</th><th class="num">Qtd.</th><th class="num">Unit.</th><th class="num">Subtotal</th></tr>
        ${v.itens.map((i) => `<tr><td>${esc(i.descricao)} <span class="muted mono">${esc(i.codigo)}</span></td>
          <td class="num">${i.quantidade}${i.quantidadeDevolvida ? ` <span class="muted">(−${i.quantidadeDevolvida})</span>` : ''}</td>
          <td class="num">${moeda(i.precoUnitario)}</td><td class="num">${moeda(i.subtotal)}</td></tr>`).join('')}
      </table></div>
      <div>
        <div class="total"><span class="muted">Subtotal</span><span>${moeda(v.subtotal)}</span></div>
        ${v.desconto > 0 ? `<div class="total"><span class="muted">Desconto (${v.descontoPercentual}%)</span><span>− ${moeda(v.desconto)}</span></div>` : ''}
        ${v.valorDevolvido > 0 ? `<div class="total"><span class="muted">Devolvido / estornado</span><span>− ${moeda(v.valorDevolvido)}</span></div>` : ''}
        <div class="total big"><span>Total líquido</span><span>${moeda(v.totalLiquido)}</span></div>
      </div>
      ${v.devolucoes.length ? `<div><b>Devoluções</b>${v.devolucoes.map((d) => `
        <div class="muted" style="margin-top:6px">${dataHora(d.data)} · ${esc(d.usuario)} · ${d.unidades} un. · ${moeda(d.valor)} — ${esc(d.motivo)}</div>`).join('')}</div>` : ''}
      ${v.status === 'Cancelada' && v.motivoCancelamentoDevolucao ? `<p class="muted">Cancelada em ${dataHora(v.canceladaOuDevolvidaEm)} — ${esc(v.motivoCancelamentoDevolucao)}</p>` : ''}`,
    aoConfirmar: async () => null,
  });
}
