// Fornecedores (RF11 - Gestor): cadastro, edição, contato e prazo de entrega para reposição.
import { api } from '../api.js';
import { esc, formularioModal, toast } from '../ui.js';

export async function render(ctx) {
  ctx.cabecalho({
    titulo: 'Fornecedores',
    crumb: 'cadastro de fornecedores e prazos de entrega usados no cálculo de reposição',
    acoes: '<button class="btn primary" id="novo-fornecedor">+ Novo fornecedor</button>',
  });

  ctx.view.innerHTML = `
    <div class="filtros">
      <input class="input search" id="busca" type="search" placeholder="Buscar por nome, CNPJ ou telefone…">
    </div>
    <div class="card flush"><div class="tabela" id="tabela"></div></div>`;

  const $ = (sel) => ctx.view.querySelector(sel);
  let busca = '';

  const carregar = async () => {
    const lista = await api.get('/fornecedores', { busca });
    if (!ctx.ativa()) return;

    $('#tabela').innerHTML = `<table>
      <tr><th>Razão Social / Nome</th><th>CNPJ / CPF</th><th>Telefone</th><th>E-mail</th><th>Endereço</th><th class="num">Prazo entrega</th><th>Situação</th><th></th></tr>
      ${lista.length === 0 ? '<tr><td colspan="8" class="vazio">Nenhum fornecedor encontrado.</td></tr>' : lista.map((f) => `
        <tr>
          <td><b>${esc(f.nome)}</b></td>
          <td class="mono">${esc(f.documento ?? '—')}</td>
          <td>${esc(f.telefone ?? '—')}</td>
          <td>${esc(f.email ?? '—')}</td>
          <td>${esc(f.endereco ?? '—')}</td>
          <td class="num">${f.prazoEntregaDias} dias</td>
          <td>${f.ativo ? '<span class="tag t-ok">Ativo</span>' : '<span class="tag t-mute">Inativo</span>'}</td>
          <td style="text-align:right"><button class="btn sm" data-editar="${f.id}">Editar</button></td>
        </tr>`).join('')}
    </table>`;

    const porId = new Map(lista.map((f) => [f.id, f]));
    $('#tabela').querySelectorAll('[data-editar]').forEach((btn) => {
      btn.onclick = async () => {
        if (await modalFornecedor(porId.get(Number(btn.dataset.editar)))) carregar();
      };
    });
  };

  let timer;
  $('#busca').addEventListener('input', (e) => {
    busca = e.target.value;
    clearTimeout(timer);
    timer = setTimeout(() => carregar().catch((err) => toast(err.message, 'erro')), 250);
  });

  document.getElementById('novo-fornecedor').onclick = async () => {
    if (await modalFornecedor()) carregar();
  };

  await carregar();
  return () => clearTimeout(timer);
}

function modalFornecedor(fornecedor = null) {
  const v = (campo, padrao = '') => esc(fornecedor?.[campo] ?? padrao);
  return formularioModal({
    titulo: fornecedor ? `Editar fornecedor · ${fornecedor.nome}` : 'Novo fornecedor',
    confirmar: fornecedor ? 'Salvar alterações' : 'Cadastrar fornecedor',
    corpo: `
      <div class="grid2">
        <div class="field span2"><label for="fo-nome">Razão Social / Nome *</label>
          <input class="input" id="fo-nome" name="nome" required value="${v('nome')}"></div>
        <div class="field"><label for="fo-doc">CNPJ / CPF</label>
          <input class="input mono" id="fo-doc" name="documento" placeholder="00.000.000/0001-00" value="${v('documento')}"></div>
        <div class="field"><label for="fo-tel">Telefone</label>
          <input class="input" id="fo-tel" name="telefone" placeholder="(11) 3333-4444" value="${v('telefone')}"></div>
        <div class="field"><label for="fo-email">E-mail</label>
          <input class="input" id="fo-email" name="email" type="email" value="${v('email')}"></div>
        <div class="field"><label for="fo-prazo">Prazo médio de entrega (dias) *</label>
          <input class="input" id="fo-prazo" name="prazoEntregaDias" type="number" min="0" required value="${v('prazoEntregaDias', 5)}"></div>
        <div class="field span2"><label for="fo-end">Endereço</label>
          <input class="input" id="fo-end" name="endereco" placeholder="Rua, número, bairro, cidade/UF" value="${v('endereco')}"></div>
        ${fornecedor ? `<label class="check span2"><input type="checkbox" name="ativo" ${fornecedor.ativo ? 'checked' : ''}> Fornecedor ativo</label>` : ''}
      </div>`,
    aoConfirmar: async (dados) => {
      const corpo = {
        nome: dados.nome,
        documento: dados.documento,
        telefone: dados.telefone,
        email: dados.email,
        endereco: dados.endereco,
        prazoEntregaDias: Number(dados.prazoEntregaDias || 0),
        ativo: fornecedor ? dados.ativo === 'on' : true,
      };
      const salvo = fornecedor ? await api.put(`/fornecedores/${fornecedor.id}`, corpo) : await api.post('/fornecedores', corpo);
      toast(fornecedor ? 'Fornecedor atualizado' : `Fornecedor ${salvo.nome} cadastrado`, 'ok');
      return salvo;
    },
  });
}
