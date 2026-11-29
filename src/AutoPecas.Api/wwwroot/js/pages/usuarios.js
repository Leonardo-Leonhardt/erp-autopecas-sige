// Usuários e perfis de acesso (somente Gestor): cadastro, edição, ativação e redefinição de senha.
import { api } from '../api.js';
import { dataHora, esc, formularioModal, tag, toast } from '../ui.js';

const PERFIL = {
  Gestor: { rotulo: 'Gestor', classe: 't-info' },
  Vendedor: { rotulo: 'Vendedor', classe: 't-mute' },
};

function situacao(u) {
  if (!u.ativo) return '<span class="tag t-mute">Inativo</span>';
  if (u.bloqueado) return '<span class="tag t-danger">Bloqueado</span>';
  if (u.trocarSenha) return '<span class="tag t-warn">Senha provisória</span>';
  return '<span class="tag t-ok">Ativo</span>';
}

/** Senha provisória aleatória (12 caracteres, com letras e números), sem caracteres ambíguos. */
function gerarSenha() {
  const letras = 'abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ';
  const numeros = '23456789';
  const sortear = (conjunto) => conjunto[crypto.getRandomValues(new Uint32Array(1))[0] % conjunto.length];
  const caracteres = Array.from({ length: 12 }, () => sortear(letras + numeros));
  caracteres[0] = sortear(letras);
  caracteres[1] = sortear(numeros);
  return caracteres.join('');
}

/** Liga o botão "Gerar" do modal aberto ao campo de senha. */
function ligarGerador() {
  const modal = document.getElementById('modal');
  modal.querySelector('[data-gerar]').addEventListener('click', () => {
    modal.querySelector('[name=senha]').value = gerarSenha();
  });
}

const campoSenha = (rotulo) => `
  <div class="field"><label for="u-senha">${rotulo} *</label>
    <div class="linha-senha">
      <input class="input mono" id="u-senha" name="senha" autocomplete="off" minlength="8" required>
      <button type="button" class="btn" data-gerar>Gerar</button>
    </div>
    <small class="muted">Mínimo de 8 caracteres, com letras e números. Será provisória: o usuário precisa trocá-la no primeiro acesso.</small>
  </div>`;

export async function render(ctx) {
  ctx.cabecalho({
    titulo: 'Usuários e acessos',
    crumb: 'o gestor administra tudo; o vendedor opera vendas e consulta o estoque',
    acoes: '<button class="btn primary" id="novo-usuario">+ Novo usuário</button>',
  });

  const lista = await api.get('/usuarios');
  if (!ctx.ativa()) return;

  ctx.view.innerHTML = `
    <div class="card flush"><div class="tabela"><table>
      <tr><th>Nome</th><th>Login</th><th>Perfil</th><th>Situação</th><th>Último acesso</th><th></th></tr>
      ${lista.map((u) => `
        <tr>
          <td><b>${esc(u.nome)}</b>${u.id === ctx.sessao.id ? ' <span class="muted">(você)</span>' : ''}</td>
          <td class="mono">${esc(u.login)}</td>
          <td>${tag(PERFIL, u.perfil)}</td>
          <td>${situacao(u)}</td>
          <td class="muted" style="white-space:nowrap">${u.ultimoAcesso ? dataHora(u.ultimoAcesso) : 'nunca'}</td>
          <td style="white-space:nowrap">
            <button class="btn sm" data-editar="${u.id}">Editar</button>
            ${u.id === ctx.sessao.id ? '' : `<button class="btn sm" data-senha="${u.id}">Redefinir senha</button>`}
          </td>
        </tr>`).join('')}
    </table></div></div>`;

  document.getElementById('novo-usuario').addEventListener('click', async () => {
    const promessa = formularioModal({
      titulo: 'Novo usuário',
      confirmar: 'Criar usuário',
      corpo: `
        <div class="field"><label for="u-nome">Nome *</label>
          <input class="input" id="u-nome" name="nome" maxlength="100" placeholder="Ex.: Ana P." required></div>
        <div class="grid2">
          <div class="field"><label for="u-login">Login *</label>
            <input class="input mono" id="u-login" name="login" maxlength="30" autocapitalize="none" spellcheck="false" required>
            <small class="muted">Letras minúsculas, números, ponto, hífen ou sublinhado.</small></div>
          <div class="field"><label for="u-perfil">Perfil *</label>
            <select class="input" id="u-perfil" name="perfil">
              <option value="Vendedor">Vendedor</option>
              <option value="Gestor">Gestor</option>
            </select></div>
        </div>
        ${campoSenha('Senha provisória')}`,
      aoConfirmar: (dados) => api.post('/usuarios', {
        nome: dados.nome, login: dados.login, perfil: dados.perfil, senha: dados.senha,
      }),
    });
    ligarGerador();
    const criado = await promessa;
    if (criado) {
      toast(`Usuário ${criado.login} criado`, 'ok');
      ctx.recarregar();
    }
  });

  ctx.view.addEventListener('click', async (e) => {
    const botao = e.target.closest('[data-editar], [data-senha]');
    if (!botao) return;
    const usuario = lista.find((u) => u.id === Number(botao.dataset.editar ?? botao.dataset.senha));
    if (!usuario) return;

    if (botao.dataset.editar) {
      // O próprio usuário não pode se desativar nem se rebaixar (a API também recusa).
      const eu = usuario.id === ctx.sessao.id;
      const atualizado = await formularioModal({
        titulo: `Editar ${usuario.login}`,
        corpo: `
          <div class="field"><label for="e-nome">Nome *</label>
            <input class="input" id="e-nome" name="nome" maxlength="100" required value="${esc(usuario.nome)}"></div>
          <div class="field"><label for="e-perfil">Perfil</label>
            <select class="input" id="e-perfil" name="perfil" ${eu ? 'disabled' : ''}>
              ${Object.keys(PERFIL).map((p) => `<option value="${p}" ${p === usuario.perfil ? 'selected' : ''}>${PERFIL[p].rotulo}</option>`).join('')}
            </select></div>
          <label class="check"><input type="checkbox" name="ativo" ${usuario.ativo ? 'checked' : ''} ${eu ? 'disabled' : ''}> Usuário ativo (pode entrar no sistema)</label>
          ${eu ? '<p class="muted">Você não pode alterar o seu próprio perfil nem desativar o seu usuário.</p>' : ''}`,
        aoConfirmar: (dados) => api.put(`/usuarios/${usuario.id}`, {
          nome: dados.nome,
          perfil: eu ? usuario.perfil : dados.perfil,
          ativo: eu ? usuario.ativo : dados.ativo === 'on',
        }),
      });
      if (atualizado) {
        toast('Usuário atualizado', 'ok');
        ctx.recarregar();
      }
      return;
    }

    const promessa = formularioModal({
      titulo: `Redefinir senha · ${usuario.login}`,
      confirmar: 'Redefinir senha',
      corpo: `
        <p class="muted">As sessões abertas de <b>${esc(usuario.nome)}</b> serão encerradas e a conta será desbloqueada, se estiver bloqueada.</p>
        ${campoSenha('Nova senha provisória')}`,
      aoConfirmar: (dados) => api.post(`/usuarios/${usuario.id}/senha`, { novaSenha: dados.senha }),
    });
    ligarGerador();
    if (await promessa) {
      toast(`Senha de ${usuario.login} redefinida`, 'ok');
      ctx.recarregar();
    }
  });
}
