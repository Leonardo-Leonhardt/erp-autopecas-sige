// Clientes (RF11): cadastro, edição, busca e desconto padrão para oficinas parceiras.
import { api } from '../api.js';
import { esc, formularioModal, percentual, toast } from '../ui.js';

export async function render(ctx) {
  ctx.cabecalho({
    titulo: 'Clientes',
    crumb: 'cadastro de clientes e oficinas parceiras com desconto automático no PDV',
    acoes: '<button class="btn primary" id="novo-cliente">+ Novo cliente</button>',
  });

  ctx.view.innerHTML = `
    <div class="filtros">
      <input class="input search" id="busca" type="search" placeholder="Buscar por nome, CPF/CNPJ ou telefone…">
    </div>
    <div class="card flush"><div class="tabela" id="tabela"></div></div>`;

  const $ = (sel) => ctx.view.querySelector(sel);
  let busca = '';

  const carregar = async () => {
    const lista = await api.get('/clientes', { busca });
    if (!ctx.ativa()) return;

    $('#tabela').innerHTML = `<table>
      <tr><th>Nome / Razão Social</th><th>CPF / CNPJ</th><th>Telefone</th><th>E-mail</th><th>Endereço</th><th class="num">Desconto</th><th>Situação</th><th></th></tr>
      ${lista.length === 0 ? '<tr><td colspan="8" class="vazio">Nenhum cliente encontrado.</td></tr>' : lista.map((c) => `
        <tr>
          <td><b>${esc(c.nome)}</b></td>
          <td class="mono">${esc(c.documento ?? '—')}</td>
          <td>${esc(c.telefone ?? '—')}</td>
          <td>${esc(c.email ?? '—')}</td>
          <td>${esc(c.endereco ?? '—')}</td>
          <td class="num">${c.descontoPercentual > 0 ? `<span class="tag t-ok">${percentual(c.descontoPercentual)}</span>` : '—'}</td>
          <td>${c.ativo ? '<span class="tag t-ok">Ativo</span>' : '<span class="tag t-mute">Inativo</span>'}</td>
          <td style="text-align:right"><button class="btn sm" data-editar="${c.id}">Editar</button></td>
        </tr>`).join('')}
    </table>`;

    const porId = new Map(lista.map((c) => [c.id, c]));
    $('#tabela').querySelectorAll('[data-editar]').forEach((btn) => {
      btn.onclick = async () => {
        if (await modalCliente(porId.get(Number(btn.dataset.editar)), ctx.ehGestor)) carregar();
      };
    });
  };

  let timer;
  $('#busca').addEventListener('input', (e) => {
    busca = e.target.value;
    clearTimeout(timer);
    timer = setTimeout(() => carregar().catch((err) => toast(err.message, 'erro')), 250);
  });

  document.getElementById('novo-cliente').onclick = async () => {
    if (await modalCliente(null, ctx.ehGestor)) carregar();
  };

  await carregar();
  return () => clearTimeout(timer);
}

// O desconto padrão só é editável pelo Gestor (a API também bloqueia): vale em toda venda do cliente.
function modalCliente(cliente = null, gestor = false) {
  const v = (campo, padrao = '') => esc(cliente?.[campo] ?? padrao);
  return formularioModal({
    titulo: cliente ? `Editar cliente · ${cliente.nome}` : 'Novo cliente',
    confirmar: cliente ? 'Salvar alterações' : 'Cadastrar cliente',
    corpo: `
      <div class="grid2">
        <div class="field span2"><label for="c-nome">Nome / Razão Social *</label>
          <input class="input" id="c-nome" name="nome" required value="${v('nome')}"></div>
        <div class="field"><label for="c-doc">CPF / CNPJ</label>
          <input class="input mono" id="c-doc" name="documento" placeholder="00.000.000/0001-00" value="${v('documento')}"></div>
        <div class="field"><label for="c-tel">Telefone / WhatsApp</label>
          <input class="input" id="c-tel" name="telefone" placeholder="(31) 99999-9999" value="${v('telefone')}"></div>
        <div class="field"><label for="c-email">E-mail</label>
          <input class="input" id="c-email" name="email" type="email" value="${v('email')}"></div>
        <div class="field"><label for="c-desc">Desconto padrão (%)</label>
          <input class="input" id="c-desc" name="descontoPercentual" type="number" min="0" max="30" step="0.5" value="${v('descontoPercentual', 0)}" ${gestor ? '' : 'readonly title="Só o gestor define o desconto padrão"'}></div>
        <div class="field span2"><label for="c-end">Endereço</label>
          <input class="input" id="c-end" name="endereco" placeholder="Rua, número, bairro, cidade/UF" value="${v('endereco')}"></div>
        ${cliente ? `<label class="check span2"><input type="checkbox" name="ativo" ${cliente.ativo ? 'checked' : ''}> Cliente ativo para novas vendas</label>` : ''}
      </div>`,
    aoConfirmar: async (dados) => {
      const corpo = {
        nome: dados.nome,
        documento: dados.documento,
        telefone: dados.telefone,
        email: dados.email,
        endereco: dados.endereco,
        descontoPercentual: Number(dados.descontoPercentual || 0),
        ativo: cliente ? dados.ativo === 'on' : true,
      };
      const salvo = cliente ? await api.put(`/clientes/${cliente.id}`, corpo) : await api.post('/clientes', corpo);
      toast(cliente ? 'Cliente atualizado' : `Cliente ${salvo.nome} cadastrado`, 'ok');
      return salvo;
    },
  });
}
