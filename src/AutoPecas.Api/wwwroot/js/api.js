// Cliente HTTP da API. Erros de regra de negócio chegam como { erro: "mensagem" }.

export class ErroApi extends Error {
  constructor(mensagem, status) {
    super(mensagem);
    this.status = status;
  }
}

// Nestas rotas um 401 é esperado (login errado, ninguém logado ainda) e não significa sessão expirada.
const ROTAS_DE_SESSAO = ['/auth/login', '/auth/me'];

const MENSAGENS_PADRAO = {
  401: 'Sua sessão expirou. Entre novamente.',
  403: 'Você não tem permissão para esta operação.',
};

async function requisitar(metodo, caminho, corpo) {
  const resposta = await fetch(`/api${caminho}`, {
    method: metodo,
    headers: corpo === undefined ? {} : { 'Content-Type': 'application/json' },
    body: corpo === undefined ? undefined : JSON.stringify(corpo),
  });
  const texto = await resposta.text();
  let dados = null;
  try { dados = texto ? JSON.parse(texto) : null; } catch { /* resposta que não é JSON */ }
  if (!resposta.ok) {
    if (resposta.status === 401 && !ROTAS_DE_SESSAO.includes(caminho)) {
      window.dispatchEvent(new Event('sessao-expirada'));
    }
    throw new ErroApi(
      dados?.erro ?? dados?.title ?? MENSAGENS_PADRAO[resposta.status] ?? `Erro ${resposta.status} ao acessar o servidor.`,
      resposta.status);
  }
  return dados;
}

function query(params) {
  const q = new URLSearchParams();
  for (const [chave, valor] of Object.entries(params)) {
    if (valor !== undefined && valor !== null && valor !== '') q.set(chave, valor);
  }
  const s = q.toString();
  return s ? `?${s}` : '';
}

export const api = {
  get: (caminho, params = {}) => requisitar('GET', caminho + query(params)),
  post: (caminho, corpo = {}) => requisitar('POST', caminho, corpo),
  put: (caminho, corpo = {}) => requisitar('PUT', caminho, corpo),
};
