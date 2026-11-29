// Relatórios gerenciais (RF10): vendas por período, maior giro, baixa rotatividade e estoque valorizado.
import { api } from '../api.js';
import { dataCurta, dataISO, esc, moeda, numero, percentual } from '../ui.js';

const ATALHOS = [
  ['7', 'Últimos 7 dias'],
  ['30', 'Últimos 30 dias'],
  ['90', 'Últimos 90 dias'],
  ['mes', 'Este mês'],
];

function periodoDoAtalho(atalho) {
  const hoje = new Date();
  if (atalho === 'mes') return { de: dataISO(new Date(hoje.getFullYear(), hoje.getMonth(), 1)), ate: dataISO(hoje) };
  const de = new Date(hoje);
  de.setDate(de.getDate() - Number(atalho) + 1);
  return { de: dataISO(de), ate: dataISO(hoje) };
}

export async function render(ctx) {
  const padrao = periodoDoAtalho('30');
  const de = ctx.query.get('de') ?? padrao.de;
  const ate = ctx.query.get('ate') ?? padrao.ate;

  ctx.cabecalho({
    titulo: 'Relatórios',
    crumb: 'valores líquidos: já descontam devoluções e cancelamentos',
    acoes: '<button class="btn" id="imprimir">Imprimir</button>',
  });
  document.getElementById('imprimir').addEventListener('click', () => window.print());

  const r = await api.get('/relatorios', { de, ate });
  if (!ctx.ativa()) return;
  const v = r.vendas;
  const max = Math.max(...v.porDia.map((d) => d.vendas), 1);
  // Com muitos dias, mostra o rótulo só em alguns para não embolar.
  const passoRotulo = Math.ceil(v.porDia.length / 15);

  ctx.view.innerHTML = `
    <form class="filtros" id="periodo">
      <div class="field"><label for="r-de">De</label><input class="input" id="r-de" name="de" type="date" value="${de}" max="${dataISO()}"></div>
      <div class="field"><label for="r-ate">Até</label><input class="input" id="r-ate" name="ate" type="date" value="${ate}" max="${dataISO()}"></div>
      <button class="btn primary" style="align-self:flex-end">Gerar</button>
      <div class="chips" style="align-self:flex-end">
        ${ATALHOS.map(([id, rotulo]) => {
          const p = periodoDoAtalho(id);
          return `<a class="chip ${p.de === de && p.ate === ate ? 'on' : ''}" href="#/relatorios?de=${p.de}&ate=${p.ate}">${rotulo}</a>`;
        }).join('')}
      </div>
    </form>

    <div class="grid4">
      <div class="card kpi"><div class="l">Faturamento líquido</div><div class="v">${moeda(v.faturamentoLiquido)}</div>
        <div class="d muted">bruto ${moeda(v.faturamentoBruto)} · desc. ${moeda(v.descontos)}${v.devolucoes ? ` · dev. ${moeda(v.devolucoes)}` : ''}</div></div>
      <div class="card kpi"><div class="l">Vendas no período</div><div class="v">${numero(v.qtdVendas)}</div>
        <div class="d muted">ticket médio ${moeda(v.ticketMedio)}${v.devolvidas ? ` · ${v.devolvidas} devolvida(s) por inteiro` : ''}</div></div>
      <div class="card kpi"><div class="l">Lucro bruto</div><div class="v ${v.lucroBruto < 0 ? 'c-danger' : ''}">${moeda(v.lucroBruto)}</div>
        <div class="d muted">margem ${percentual(v.margemPercentual)} · CMV ${moeda(v.custoMercadorias)}</div></div>
      <div class="card kpi"><div class="l">Estoque valorizado (custo)</div><div class="v">${moeda(r.estoqueValorizado.reduce((s, c) => s + c.valorCusto, 0))}</div>
        <div class="d muted">a preço de venda ${moeda(r.estoqueValorizado.reduce((s, c) => s + c.valorVenda, 0))}</div></div>
    </div>

    <div class="card">
      <h3>Vendas por dia <span class="sub">${dataCurta(r.de)} a ${dataCurta(r.ate)}</span></h3>
      <div class="bars denso">
        ${v.porDia.map((d, i) => `<div class="bar" title="${dataCurta(d.dia)}: ${moeda(d.vendas)} · ${d.unidadesBaixadas} un.">
          <i style="height:${Math.round((d.vendas / max) * 100)}%"></i>${i % passoRotulo === 0 ? dataCurta(d.dia) : '&nbsp;'}</div>`).join('')}
      </div>
    </div>

    <div class="row">
      ${tabelaAgrupada('Por forma de pagamento', v.porPagamento, v.faturamentoLiquido)}
      ${tabelaAgrupada('Por vendedor', v.porVendedor, v.faturamentoLiquido)}
    </div>

    <div class="row">
      <div class="card flush">
        <h3>Maior giro <span class="sub">mais vendidas no período</span></h3>
        <div class="tabela"><table>
          <tr><th>#</th><th>Peça</th><th class="num">Vendidas</th><th class="num">Receita</th><th class="num">Saldo</th></tr>
          ${r.maiorGiro.length === 0 ? '<tr><td colspan="5" class="vazio">Sem vendas no período.</td></tr>' : r.maiorGiro.map((g, i) => `<tr>
            <td class="muted">${i + 1}</td>${celulaPeca(g)}
            <td class="num"><b>${g.vendidas}</b></td><td class="num">${moeda(g.receita)}</td><td class="num">${g.saldo}</td></tr>`).join('')}
        </table></div>
      </div>
      <div class="card flush">
        <h3>Baixa rotatividade <span class="sub">menos vendidas, com estoque parado</span></h3>
        <div class="tabela"><table>
          <tr><th>Peça</th><th class="num">Vendidas</th><th class="num">Saldo</th><th class="num">Valor parado</th><th class="num">Sem venda há</th></tr>
          ${r.baixaRotatividade.map((g) => `<tr>${celulaPeca(g)}
            <td class="num ${g.vendidas === 0 ? 'c-danger' : ''}">${g.vendidas}</td><td class="num">${g.saldo}</td>
            <td class="num">${moeda(g.valorEmEstoque)}</td><td class="num">${g.diasSemVenda} dias</td></tr>`).join('')}
        </table></div>
      </div>
    </div>

    <div class="card flush">
      <h3>Posição valorizada do estoque <span class="sub">por categoria, na data de hoje</span></h3>
      <div class="tabela"><table>
        <tr><th>Categoria</th><th class="num">SKUs</th><th class="num">Unidades</th><th class="num">Valor a custo</th><th class="num">Valor a preço de venda</th><th class="num">% do estoque</th></tr>
        ${(() => {
          const total = r.estoqueValorizado.reduce((s, c) => s + c.valorCusto, 0) || 1;
          return r.estoqueValorizado.map((c) => `<tr><td><b>${esc(c.categoria)}</b></td><td class="num">${c.skus}</td>
            <td class="num">${numero(c.unidades)}</td><td class="num">${moeda(c.valorCusto)}</td><td class="num">${moeda(c.valorVenda)}</td>
            <td class="num">${percentual(Math.round((c.valorCusto / total) * 1000) / 10)}</td></tr>`).join('');
        })()}
      </table></div>
    </div>`;

  ctx.view.querySelector('#periodo').addEventListener('submit', (e) => {
    e.preventDefault();
    const d = Object.fromEntries(new FormData(e.target));
    location.hash = `#/relatorios?de=${d.de}&ate=${d.ate}`;
  });
}

const celulaPeca = (g) =>
  `<td><a href="#/estoque/${g.pecaId}"><b>${esc(g.descricao)}</b></a><div class="muted mono">${esc(g.codigo)}</div></td>`;

function tabelaAgrupada(titulo, linhas, total) {
  return `<div class="card flush">
    <h3>${titulo}</h3>
    <div class="tabela"><table>
      <tr><th></th><th class="num">Vendas</th><th class="num">Valor líquido</th><th class="num">Participação</th></tr>
      ${linhas.length === 0 ? '<tr><td colspan="4" class="vazio">Sem vendas no período.</td></tr>' : linhas.map((l) => `<tr>
        <td><b>${esc(l.chave)}</b></td><td class="num">${l.vendas}</td><td class="num">${moeda(l.valor)}</td>
        <td class="num">${total > 0 ? percentual(Math.round((l.valor / total) * 1000) / 10) : '—'}</td></tr>`).join('')}
    </table></div>
  </div>`;
}
