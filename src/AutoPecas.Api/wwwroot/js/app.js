// Roteador da SPA (hash), sessão do usuário e contexto compartilhado entre as telas.
import { api } from './api.js';
import { esc, formularioModal, toast } from './ui.js';
import * as dashboard from './pages/dashboard.js';
import * as venda from './pages/venda.js';
import * as vendas from './pages/vendas.js';
import * as estoque from './pages/estoque.js';
import * as peca from './pages/peca.js';
import * as movimentacoes from './pages/movimentacoes.js';
import * as reposicao from './pages/reposicao.js';
import * as clientes from './pages/clientes.js';
import * as fornecedores from './pages/fornecedores.js';
import * as usuarios from './pages/usuarios.js';
import * as relatorios from './pages/relatorios.js';

// `gestor: true` marca as telas restritas ao perfil Gestor (a API também bloqueia essas rotas).
const rotas = [
  { padrao: /^dashboard$/, pagina: dashboard, menu: 'dashboard', gestor: true },
  { padrao: /^venda$/, pagina: venda, menu: 'venda' },
  { padrao: /^vendas$/, pagina: vendas, menu: 'vendas' },
  { padrao: /^estoque$/, pagina: estoque, menu: 'estoque' },
  { padrao: /^estoque\/(\d+)$/, pagina: peca, menu: 'estoque' },
  { padrao: /^movimentacoes$/, pagina: movimentacoes, menu: 'movimentacoes' },
  { padrao: /^reposicao$/, pagina: reposicao, menu: 'reposicao', gestor: true },
  { padrao: /^relatorios$/, pagina: relatorios, menu: 'relatorios', gestor: true },
  { padrao: /^clientes$/, pagina: clientes, menu: 'clientes' },
  { padrao: /^fornecedores$/, pagina: fornecedores, menu: 'fornecedores', gestor: true },
  { padrao: /^usuarios$/, pagina: usuarios, menu: 'usuarios', gestor: true },
];

const $ = (id) => document.getElementById(id);
let view = $('view');
let limparPaginaAtual = null;
let navegacao = 0;

/** Usuário logado: { id, nome, login, perfil, trocarSenha } ou null quando ninguém entrou. */
let sessao = null;
const ehGestor = () => sessao?.perfil === 'Gestor';
const rotaInicial = () => (ehGestor() ? 'dashboard' : 'venda');

function cabecalho({ titulo, crumb = '', acoes = '' }) {
  $('titulo').innerHTML = titulo;
  $('crumb').innerHTML = crumb;
  $('acoes').innerHTML = acoes;
  document.title = `${$('titulo').textContent} · AutoPeças Gestão`;
}

async function renderizar() {
  if (!sessao) return;
  const [caminhoBruto, busca = ''] = location.hash.replace(/^#\/?/, '').split('?');
  const caminho = caminhoBruto || rotaInicial();
  const id = ++navegacao;
  const rota = rotas.find((r) => r.padrao.test(caminho));
  if (!rota || (rota.gestor && !ehGestor())) { location.hash = `#/${rotaInicial()}`; return; }

  limparPaginaAtual?.();
  limparPaginaAtual = null;
  document.querySelectorAll('.nav').forEach((n) => n.classList.toggle('active', n.dataset.rota === rota.menu));
  fecharGaveta();
  // Troca o elemento da tela para descartar os event listeners da página anterior.
  const novaView = view.cloneNode(false);
  view.replaceWith(novaView);
  view = novaView;
  view.innerHTML = '<div class="carregando">Carregando…</div>';

  const ctx = {
    view,
    params: caminho.match(rota.padrao).slice(1),
    query: new URLSearchParams(busca),
    sessao,
    ehGestor: ehGestor(),
    cabecalho,
    // Evita que uma tela lenta sobrescreva a tela para a qual o usuário já navegou.
    ativa: () => id === navegacao,
    recarregar: renderizar,
  };

  try {
    const limpar = await rota.pagina.render(ctx);
    if (ctx.ativa()) limparPaginaAtual = limpar ?? null;
    else limpar?.();
  } catch (erro) {
    if (!ctx.ativa() || !sessao) return;
    cabecalho({ titulo: 'Erro' });
    view.innerHTML = `<div class="card vazio">Não foi possível carregar esta tela.<br><span class="c-danger">${esc(erro.message)}</span><br><br><button class="btn" id="tentar">Tentar novamente</button></div>`;
    view.querySelector('#tentar').onclick = renderizar;
    toast(erro.message, 'erro');
  }
}

// ---------- sessão: login, logout e troca de senha ----------

const iniciais = (nome) => nome.split(/\s+/).map((p) => p[0]).join('').slice(0, 2).toUpperCase();

function mostrarLogin(mensagem = '') {
  sessao = null;
  navegacao++; // descarta qualquer tela que ainda esteja carregando
  limparPaginaAtual?.();
  limparPaginaAtual = null;
  view.innerHTML = ''; // não deixa dados do usuário anterior no DOM
  if ($('modal').open) $('modal').close();
  $('app').hidden = true;
  $('login').hidden = false;
  document.title = 'Entrar · AutoPeças Gestão';
  const erro = $('erro-login');
  erro.textContent = mensagem;
  erro.hidden = !mensagem;
  $('form-login').reset();
  $('l-login').focus();
}

async function entrar(usuario) {
  sessao = usuario;
  $('login').hidden = true;
  $('app').hidden = false;
  $('nome-usuario').textContent = usuario.nome;
  $('papel').textContent = usuario.perfil;
  $('avatar').textContent = iniciais(usuario.nome);
  document.querySelectorAll('[data-gestor]').forEach((el) => { el.hidden = !ehGestor(); });

  if (usuario.trocarSenha) {
    // Senha provisória: sem trocar não há acesso. Cancelar equivale a sair.
    const atualizado = await modalTrocarSenha({ obrigatoria: true });
    if (!atualizado) { await sair(); return; }
    sessao = atualizado;
    toast('Senha definida. Bem-vindo(a)!', 'ok');
  }
  renderizar();
}

async function sair() {
  try { await api.post('/auth/logout'); } catch { /* a sessão já estava encerrada */ }
  location.hash = '';
  mostrarLogin();
}

function modalTrocarSenha({ obrigatoria = false } = {}) {
  return formularioModal({
    titulo: obrigatoria ? 'Defina uma nova senha' : 'Alterar senha',
    confirmar: 'Salvar senha',
    rotuloCancelar: obrigatoria ? 'Sair' : 'Cancelar',
    corpo: `
      ${obrigatoria ? '<p class="muted">Você está usando uma senha provisória. Escolha uma senha pessoal para continuar.</p>' : ''}
      <div class="field"><label for="s-atual">Senha atual *</label>
        <input class="input" id="s-atual" name="senhaAtual" type="password" autocomplete="current-password" required></div>
      <div class="field"><label for="s-nova">Nova senha *</label>
        <input class="input" id="s-nova" name="novaSenha" type="password" autocomplete="new-password" minlength="8" required>
        <small class="muted">Mínimo de 8 caracteres, com letras e números.</small></div>
      <div class="field"><label for="s-conf">Confirmar nova senha *</label>
        <input class="input" id="s-conf" name="confirmacao" type="password" autocomplete="new-password" required></div>`,
    aoConfirmar: async (dados) => {
      if (dados.novaSenha !== dados.confirmacao) throw new Error('A confirmação não confere com a nova senha.');
      return api.post('/auth/senha', { senhaAtual: dados.senhaAtual, novaSenha: dados.novaSenha });
    },
  });
}

$('form-login').addEventListener('submit', async (e) => {
  e.preventDefault();
  const form = e.currentTarget;
  const botao = form.querySelector('[type=submit]');
  const erro = $('erro-login');
  erro.hidden = true;
  botao.disabled = true;
  try {
    const usuario = await api.post('/auth/login', {
      login: form.elements.login.value,
      senha: form.elements.senha.value,
    });
    form.reset();
    await entrar(usuario);
  } catch (falha) {
    erro.textContent = falha.message;
    erro.hidden = false;
    form.elements.senha.value = '';
    form.elements.senha.focus();
  } finally {
    botao.disabled = false;
  }
});

$('sair').addEventListener('click', sair);

$('alterar-senha').addEventListener('click', async () => {
  const atualizado = await modalTrocarSenha();
  if (atualizado) {
    sessao = atualizado;
    toast('Senha alterada', 'ok');
  }
});

// Qualquer 401 fora do login significa que a sessão acabou (expirou, usuário desativado ou senha trocada).
window.addEventListener('sessao-expirada', () => {
  if (sessao) mostrarLogin('Sua sessão expirou. Entre novamente.');
});

// ---------- menu lateral ----------
// Computador: o ☰ recolhe/mostra o menu (e lembra a escolha). Celular: abre/fecha a gaveta por cima da tela.
const celular = window.matchMedia('(max-width: 760px)');
const MENU_KEY = 'autopecas.menuRecolhido';

function atualizarBotaoMenu() {
  const visivel = celular.matches ? $('menu').classList.contains('aberto') : !$('app').classList.contains('menu-recolhido');
  $('menu-toggle').setAttribute('aria-expanded', String(visivel));
}

function fecharGaveta() {
  $('menu').classList.remove('aberto');
  atualizarBotaoMenu();
}

try { $('app').classList.toggle('menu-recolhido', localStorage.getItem(MENU_KEY) === '1'); } catch { /* sem armazenamento */ }

$('menu-toggle').addEventListener('click', () => {
  if (celular.matches) {
    $('menu').classList.toggle('aberto');
  } else {
    const recolhido = $('app').classList.toggle('menu-recolhido');
    try { localStorage.setItem(MENU_KEY, recolhido ? '1' : '0'); } catch { /* sem armazenamento */ }
  }
  atualizarBotaoMenu();
});
$('menu-fundo').addEventListener('click', fecharGaveta); // toque fora fecha a gaveta
document.addEventListener('keydown', (e) => {
  if (e.key === 'Escape' && $('menu').classList.contains('aberto') && !$('modal').open) fecharGaveta();
});
celular.addEventListener('change', fecharGaveta);
atualizarBotaoMenu();

window.addEventListener('hashchange', renderizar);

// Início: retoma a sessão se o cookie ainda for válido; senão, mostra o login.
(async () => {
  try {
    await entrar(await api.get('/auth/me'));
  } catch {
    mostrarLogin();
  }
})();
