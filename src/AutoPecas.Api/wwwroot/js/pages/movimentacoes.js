// Histórico geral de movimentações de estoque: trilha de auditoria com data, usuário, tipo e saldo (RF09).
import { api } from '../api.js';
import { esc, linhaMovimentacao, TIPO_MOV } from '../ui.js';

export async function render(ctx) {
  const filtro = {
    tipo: ctx.query.get('tipo') ?? '',
    de: ctx.query.get('de') ?? '',
    ate: ctx.query.get('ate') ?? '',
    usuario: ctx.query.get('usuario') ?? '',
  };
  const link = (mudancas) => {
    const q = new URLSearchParams(Object.entries({ ...filtro, ...mudancas }).filter(([, v]) => v)).toString();
    return `#/movimentacoes${q ? `?${q}` : ''}`;
  };

  ctx.cabecalho({
    titulo: 'Movimentações',
    crumb: 'toda alteração de saldo ou reserva gera um lançamento',
  });

  const [movimentacoes, usuarios] = await Promise.all([
    api.get('/movimentacoes', { ...filtro, limite: 300 }),
    api.get('/movimentacoes/usuarios'),
  ]);
  if (!ctx.ativa()) return;

  ctx.view.innerHTML = `
    <div class="chips">
      <a class="chip ${filtro.tipo === '' ? 'on' : ''}" href="${link({ tipo: '' })}">Todas</a>
      ${Object.entries(TIPO_MOV).map(([valor, { rotulo }]) =>
        `<a class="chip ${valor === filtro.tipo ? 'on' : ''}" href="${link({ tipo: valor })}">${rotulo}</a>`).join('')}
    </div>
    <form class="filtros" id="filtros">
      <div class="field"><label for="m-de">De</label><input class="input" id="m-de" name="de" type="date" value="${esc(filtro.de)}"></div>
      <div class="field"><label for="m-ate">Até</label><input class="input" id="m-ate" name="ate" type="date" value="${esc(filtro.ate)}"></div>
      <div class="field"><label for="m-usuario">Usuário</label>
        <select class="input" id="m-usuario" name="usuario"><option value="">Todos</option>
          ${usuarios.map((u) => `<option ${u === filtro.usuario ? 'selected' : ''}>${esc(u)}</option>`).join('')}
        </select></div>
      <button class="btn" style="align-self:flex-end">Filtrar</button>
      ${filtro.de || filtro.ate || filtro.usuario ? `<a class="btn link" style="align-self:center" href="${link({ de: '', ate: '', usuario: '' })}">Limpar filtros</a>` : ''}
    </form>
    <div class="card">
      <h3>Lançamentos <span class="sub">${movimentacoes.length} registro(s)${movimentacoes.length === 300 ? ' · mostrando os 300 mais recentes' : ''}</span></h3>
      <div class="timeline">
        ${movimentacoes.length === 0 ? '<p class="muted">Nenhuma movimentação.</p>'
          : movimentacoes.map((m) => linhaMovimentacao(m, { mostrarPeca: true })).join('')}
      </div>
    </div>`;

  ctx.view.querySelector('#filtros').addEventListener('submit', (e) => {
    e.preventDefault();
    location.hash = link(Object.fromEntries(new FormData(e.target)));
  });
}
