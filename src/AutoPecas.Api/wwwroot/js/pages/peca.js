// Detalhe da peça: indicadores, cadastro, movimentação manual, ajuste de inventário e histórico.
import { api } from '../api.js';
import { esc, formularioModal, linhaMovimentacao, moeda, numero, percentual, tagEstoque, toast } from '../ui.js';
import { formularioPeca } from './estoque.js';

export async function render(ctx) {
  const [id] = ctx.params;
  const [detalhe, movimentacoes] = await Promise.all([
    api.get(`/pecas/${id}`),
    api.get('/movimentacoes', { pecaId: id, limite: 50 }),
  ]);
  if (!ctx.ativa()) return;

  const { peca: p } = detalhe;
  ctx.cabecalho({
    titulo: `${esc(p.descricao)} · ${esc(p.fabricante)} ${p.ativo ? tagEstoque(p.status) : '<span class="tag t-mute">Inativa</span>'}`,
    crumb: '<a href="#/estoque">Estoque</a> /',
    acoes: !ctx.ehGestor ? '' : p.ativo
      ? '<button class="btn" id="mov-manual">Entrada / Saída manual</button><button class="btn" id="ajuste">Ajuste de inventário</button><button class="btn" id="editar">Editar</button><button class="btn danger" id="inativar">Inativar</button>'
      : '<button class="btn" id="editar">Editar</button><button class="btn primary" id="reativar">Reativar peça</button>',
  });

  const cobertura = detalhe.coberturaDias;
  ctx.view.innerHTML = `
    ${p.ativo ? '' : '<div class="banner warn">Peça inativa: não aparece na venda nem na sugestão de compra. Saldo e histórico continuam registrados.</div>'}
    <div class="grid4">
      <div class="card kpi"><div class="l">Disponível para venda</div><div class="v">${Math.max(0, p.disponivel)} un.</div>
        <div class="d muted">Saldo físico ${p.saldo}${p.reservado ? ` · ${p.reservado} reservada(s)` : ''} · Mín. ${p.estoqueMinimo} · Máx. ${p.estoqueMaximo}</div></div>
      <div class="card kpi"><div class="l">Vendidas (30 dias)</div><div class="v">${numero(detalhe.vendidasUltimos30Dias)} un.</div>
        <div class="d ${detalhe.curva === 'A' ? 'up' : 'muted'}">Curva ${detalhe.curva}${detalhe.curva === 'A' ? ' · giro alto' : ''}</div></div>
      <div class="card kpi"><div class="l">Cobertura estimada</div>
        <div class="v ${cobertura !== null && cobertura < (p.prazoEntregaDias ?? 0) + 3 ? 'c-warn' : ''}">${cobertura === null ? '—' : `${numero(cobertura)} dias`}</div>
        <div class="d muted">${cobertura === null ? 'sem vendas nos últimos 30 dias' : 'pela média de vendas'}</div></div>
      <div class="card kpi"><div class="l">Margem</div><div class="v">${percentual(detalhe.margemPercentual)}</div>
        <div class="d muted">custo méd. ${moeda(p.custoMedio)} · preço ${moeda(p.precoVenda)}</div></div>
    </div>

    <div class="row">
      <div class="card">
        <h3>Dados da peça</h3>
        <div class="grid2">
          ${campo('Código interno', p.codigo, true)}
          ${campo('Código do fabricante', p.codigoFabricante ?? '—', true)}
          ${campo('Fabricante', p.fabricante || '—')}
          ${campo('Categoria', p.categoria)}
          ${campo('Localização', p.localizacao, true)}
          <div class="field span2"><span>Aplicação (veículos compatíveis)</span><div class="input">${esc(p.aplicacao)}</div></div>
          ${campo('Fornecedor principal', p.fornecedor ?? '—')}
          ${campo('Prazo de entrega', p.prazoEntregaDias ? `${p.prazoEntregaDias} dias` : '—')}
        </div>
      </div>
      <div class="card" style="flex:1.3">
        <h3>Movimentações <span class="sub">saldo recalculado a cada lançamento</span></h3>
        <div class="timeline">
          ${movimentacoes.length === 0 ? '<p class="muted">Sem movimentações.</p>' : movimentacoes.map((m) => linhaMovimentacao(m)).join('')}
        </div>
      </div>
    </div>`;

  document.getElementById('editar')?.addEventListener('click', async () => {
    if (await formularioPeca(ctx, p)) ctx.recarregar();
  });

  // RF02: inativar tira a peça da venda e da reposição sem apagar o histórico.
  document.getElementById('inativar')?.addEventListener('click', async () => {
    const ok = await formularioModal({
      titulo: `Inativar ${p.codigo}?`,
      confirmar: 'Inativar peça',
      corpo: `<p style="line-height:1.5">A peça deixa de aparecer na venda e na sugestão de compra. O saldo (${p.saldo} un.)
        e o histórico continuam registrados, e ela pode ser reativada depois.</p>`,
      aoConfirmar: () => api.post(`/pecas/${p.id}/inativar`),
    });
    if (ok) { toast('Peça inativada', 'ok'); ctx.recarregar(); }
  });

  document.getElementById('reativar')?.addEventListener('click', async (e) => {
    e.currentTarget.disabled = true;
    try {
      await api.post(`/pecas/${p.id}/reativar`);
      toast('Peça reativada', 'ok');
      ctx.recarregar();
    } catch (erro) {
      toast(erro.message, 'erro');
      e.currentTarget.disabled = false;
    }
  });

  document.getElementById('mov-manual')?.addEventListener('click', async () => {
    const ok = await formularioModal({
      titulo: `Movimentação manual · ${p.codigo}`,
      confirmar: 'Registrar movimentação',
      corpo: `
        <p class="muted">Saldo físico: <b>${p.saldo}</b> · Disponível para saída: <b>${Math.max(0, p.disponivel)}</b>.</p>
        <div class="grid2">
          <div class="field"><label for="m-tipo">Tipo de movimentação *</label>
            <select class="input" id="m-tipo" name="tipo" required>
              <option value="Entrada">Entrada avulsa (compra/bonificação)</option>
              <option value="Saida">Perda / descarte (avaria, extravio)</option>
            </select></div>
          <div class="field"><label for="m-qtd">Quantidade *</label>
            <input class="input" id="m-qtd" name="quantidade" type="number" min="1" required value="1"></div>
          <div class="field"><label for="m-doc">Documento / referência</label>
            <input class="input" id="m-doc" name="documento" placeholder="NF avulsa, termo de descarte…"></div>
          <div class="field"><label for="m-custo">Custo unitário (opcional, p/ entrada)</label>
            <input class="input" id="m-custo" name="custoUnitario" type="number" min="0" step="0.01" placeholder="${p.custoMedio}"></div>
          <div class="field span2"><label for="m-motivo">Justificativa / motivo *</label>
            <input class="input" id="m-motivo" name="motivo" required placeholder="Ex.: Peça avariada no transporte, compra emergencial…"></div>
        </div>`,
      aoConfirmar: (dados) => api.post(`/pecas/${p.id}/movimentacoes`, {
        tipo: dados.tipo,
        quantidade: Number(dados.quantidade),
        custoUnitario: dados.custoUnitario ? Number(dados.custoUnitario) : null,
        documento: dados.documento,
        motivo: dados.motivo,
      }),
    });
    if (ok) {
      toast('Movimentação manual registrada', 'ok');
      ctx.recarregar();
    }
  });

  document.getElementById('ajuste')?.addEventListener('click', async () => {
    const ok = await formularioModal({
      titulo: `Ajuste de inventário · ${p.codigo}`,
      confirmar: 'Registrar ajuste',
      corpo: `
        <p class="muted">Saldo no sistema: <b>${p.saldo}</b>${p.reservado ? ` (${p.reservado} reservada(s))` : ''}. Informe a quantidade contada na prateleira; a diferença fica registrada no histórico.</p>
        <div class="field"><label for="a-saldo">Saldo contado *</label><input class="input" id="a-saldo" name="saldoContado" type="number" min="0" required value="${p.saldo}"></div>
        <div class="field"><label for="a-motivo">Justificativa *</label><input class="input" id="a-motivo" name="motivo" required placeholder="Divergência física no inventário, extravio…"></div>`,
      aoConfirmar: (dados) => api.post(`/pecas/${p.id}/ajustes`, {
        saldoContado: Number(dados.saldoContado), motivo: dados.motivo,
      }),
    });
    if (ok) {
      toast('Ajuste registrado', 'ok');
      ctx.recarregar();
    }
  });
}

const campo = (rotulo, valor, mono = false) =>
  `<div class="field"><span>${rotulo}</span><div class="input ${mono ? 'mono' : ''}">${esc(valor)}</div></div>`;
