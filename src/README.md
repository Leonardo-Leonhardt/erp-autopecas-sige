# Código fonte

> Código fonte do projeto

```
src/
└── AutoPecas.Api/
    ├── Domain/       # Entidades e regras de negócio (Peca: reservar, baixar, receber, ajustar; Usuario)
    ├── Data/         # AppDbContext (EF Core) e dados de demonstração
    ├── Services/     # Vendas, Estoque, Reposição/Compras, Dashboard, Autenticação e Usuários
    ├── Endpoints/    # Rotas da API REST (/api/...), autenticação e tratamento de erros
    └── wwwroot/      # Frontend HTML/CSS/JS (SPA servida pela própria API)
```

O protótipo estático original das telas fica em [`prototipo/`](../prototipo/).

## Regras de negócio implementadas

| Processo | Como funciona |
|---|---|
| **Venda finalizada** | Baixa automática do saldo, com uma movimentação de *Saída* por item. |
| **Orçamento** | Reserva as peças: o saldo físico não muda, mas o *disponível* (saldo − reservado) diminui. Finalizar converte a reserva em baixa; cancelar libera a reserva. |
| **Venda sem estoque** | Bloqueada: a API recusa vender mais que o disponível. |
| **Vendas simultâneas** | Controle de concorrência otimista (`Peca.Versao`): se duas vendas disputam a mesma unidade, a segunda recebe erro 409 em vez de deixar o saldo negativo. |
| **Inventário** | Ajuste para o saldo contado, registrando a diferença e o motivo. |
| **Status do estoque** | Ruptura (disponível ≤ 0), Abaixo do mínimo, Sem giro (> 180 dias sem venda) e Normal. |
| **Sugestão de compra** | Ponto de pedido = mínimo + vendas previstas no prazo do fornecedor (média dos últimos 90 dias). Sugere completar até o máximo, descontando o que já está em pedido aberto. Curva ABC por faturamento. |
| **Pedido de compra** | Gerado um pedido por fornecedor; ao receber a NF-e, entra no estoque e recalcula o custo médio ponderado. |

## Acesso e segurança (RF01, RNF03)

| Tema | Como funciona |
|---|---|
| **Senhas** | Nunca guardadas em texto: PBKDF2-HMAC-SHA256, 600 mil iterações e salt aleatório por senha (`SenhaHasher`), comparadas em tempo constante. |
| **Política de senha** | 8 a 128 caracteres, com letras e números, diferente do login. |
| **Sessão** | Cookie `HttpOnly` e `SameSite=Strict`, válido por 8 h (renovado com o uso). Com `Seguranca:ExigirHttps` o cookie também é `Secure`. |
| **Sessão sempre conferida** | A cada requisição o usuário é relido no banco: desativar, mudar o perfil ou trocar a senha encerra as sessões abertas dele. |
| **Tentativas de login** | 5 erros seguidos bloqueiam a conta por 5 min. Login inexistente, senha errada e usuário inativo recebem a mesma mensagem. |
| **Senha provisória** | Senhas criadas ou redefinidas por um gestor (e a inicial, fora da demonstração) exigem troca no primeiro acesso; até lá a API só aceita `/api/auth`. |
| **Responsável pelas operações** | Vendas, ajustes e compras gravam o **usuário logado**. O nome enviado pelo cliente é ignorado. |
| **Usuários** | Um gestor não pode desativar nem rebaixar o próprio usuário, e sempre deve restar ao menos um gestor ativo. |

### Permissões por perfil

| Recurso | Gestor | Vendedor |
|---|:-:|:-:|
| Consultar peças, categorias, clientes e movimentações | ✔ | ✔ |
| Criar, finalizar e cancelar vendas e orçamentos | ✔ | ✔ |
| Cadastrar/editar peça e ajuste de inventário | ✔ | — |
| Dashboard | ✔ | — |
| Reposição, compras e fornecedores | ✔ | — |
| Gerenciar usuários | ✔ | — |

## API

Toda a API exige login (`401` sem sessão, `403` sem permissão), exceto `POST /api/auth/login` e `POST /api/auth/logout`.

| Método | Rota | Descrição |
|---|---|---|
| POST | `/api/auth/login` | Entra com `{ login, senha }` e abre a sessão (cookie) |
| POST | `/api/auth/logout` | Encerra a sessão |
| GET | `/api/auth/me` | Usuário da sessão atual |
| POST | `/api/auth/senha` | Troca a própria senha (`{ senhaAtual, novaSenha }`) |
| GET / POST | `/api/usuarios` | **Gestor.** Lista / cria usuário |
| PUT | `/api/usuarios/{id}` | **Gestor.** Edita nome, perfil e situação |
| POST | `/api/usuarios/{id}/senha` | **Gestor.** Redefine para uma senha provisória |
| GET | `/api/dashboard` | Indicadores, vendas dos últimos 7 dias e alertas |
| GET | `/api/pecas?busca=&status=&categoria=` | Catálogo com saldo, reservado e disponível |
| GET | `/api/pecas/{id}` | Detalhe com vendas em 30 dias, cobertura, margem e curva |
| POST / PUT | `/api/pecas`, `/api/pecas/{id}` | Cadastro e edição de peça |
| POST | `/api/pecas/{id}/ajustes` | Ajuste de inventário |
| GET | `/api/movimentacoes?pecaId=&tipo=` | Histórico de movimentações |
| GET / POST | `/api/vendas` | Lista / cria venda (`finalizar: true`) ou orçamento (`finalizar: false`) |
| POST | `/api/vendas/{id}/finalizar`, `/cancelar` | Converte ou cancela orçamento |
| GET | `/api/reposicao` | Sugestão de compra e itens sem giro |
| GET / POST | `/api/compras` | Lista / gera pedidos de compra |
| POST | `/api/compras/{id}/receber`, `/cancelar` | Recebe NF-e (entrada no estoque) ou cancela |
| GET | `/api/clientes`, `/api/fornecedores` | Cadastros de apoio |
