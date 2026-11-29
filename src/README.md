# Código fonte

> Código fonte do projeto

```
src/
└── AutoPecas.Api/
    ├── Domain/       # Entidades e regras de negócio (Peca: reservar, baixar, receber, ajustar, inativar; Usuario; CPF/CNPJ)
    ├── Data/         # AppDbContext (EF Core) e dados de demonstração
    ├── Services/     # Vendas, Estoque, Reposição/Compras, Dashboard, Relatórios, Autenticação, Usuários e expiração de reservas
    ├── Endpoints/    # Rotas da API REST (/api/...), autenticação e tratamento de erros
    └── wwwroot/      # Frontend HTML/CSS/JS (SPA servida pela própria API)
```

O protótipo estático original das telas fica em [`prototipo/`](../prototipo/).

## Regras de negócio implementadas

| Processo | Como funciona |
|---|---|
| **Venda finalizada** | Baixa automática do saldo, com uma movimentação de *Saída* por item. |
| **Orçamento** | Reserva as peças: o saldo físico não muda, mas o *disponível* (saldo − reservado) diminui. Finalizar converte a reserva em baixa; cancelar libera a reserva. |
| **Validade da reserva (RF04)** | A reserva vale 24 h (`Vendas:ValidadeReservaHoras` no `appsettings.json`). Vencida, uma rotina que roda a cada minuto libera as peças e cancela o orçamento, registrando "Reserva expirada" no histórico com o usuário *Sistema*. Finalizar um orçamento vencido é recusado. |
| **Desconto (RF05)** | Informado na venda; sem informar, vale o padrão do cliente. Vendedor concede até 10% (ou o padrão do cliente, se maior); gestor até 50%. O desconto padrão do cliente (máx. 30%) só é definido pelo gestor, para o vendedor não contornar o limite. |
| **Devolução (RF07)** | Só o gestor, com motivo. Parcial (escolhendo peças e unidades) ou total. Estorna as unidades ao estoque e o valor proporcional, já com o desconto da venda. Devolvida por inteiro, a venda vira *Devolvida*. |
| **Movimentação manual (RF03)** | Entrada avulsa ou perda/descarte, sempre com justificativa. A perda tem tipo próprio (*Perda*) no histórico, separada das saídas por venda. |
| **Peça inativa (RF02)** | Sai da venda, da sugestão de compra e dos alertas, mas mantém saldo e histórico. Não pode ser inativada com reservas em aberto. |
| **CPF/CNPJ (RF11)** | Opcional, mas se informado é validado pelos dígitos verificadores e gravado formatado. |
| **Venda sem estoque** | Bloqueada: a API recusa vender mais que o disponível. |
| **Vendas simultâneas** | Controle de concorrência otimista (`Peca.Versao`): se duas vendas disputam a mesma unidade, a segunda recebe erro 409 em vez de deixar o saldo negativo. |
| **Inventário** | Ajuste para o saldo contado, registrando a diferença e o motivo. |
| **Status do estoque (RF08)** | Ruptura (disponível ≤ 0), Mínimo atingido (disponível ≤ mínimo), Sem giro (> 180 dias sem venda) e Normal. |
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
| Criar e finalizar vendas; cancelar orçamentos | ✔ | ✔ |
| Desconto na venda | até 50% | até 10% |
| Devolver ou cancelar venda finalizada | ✔ | — |
| Definir desconto padrão de cliente | ✔ | — |
| Cadastrar/editar/inativar peça, movimentação manual e ajuste de inventário | ✔ | — |
| Dashboard | ✔ | — |
| Reposição, compras, fornecedores e relatórios | ✔ | — |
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
| GET | `/api/pecas?busca=&status=&categoria=&inativas=` | Catálogo com saldo, reservado e disponível (`inativas=true` lista as inativas) |
| GET | `/api/pecas/{id}` | Detalhe com vendas em 30 dias, cobertura, margem e curva |
| POST / PUT | `/api/pecas`, `/api/pecas/{id}` | Cadastro e edição de peça |
| POST | `/api/pecas/{id}/ajustes` | Ajuste de inventário |
| POST | `/api/pecas/{id}/movimentacoes` | Entrada avulsa ou perda/descarte (`tipo`: `Entrada` / `Saida`) |
| POST | `/api/pecas/{id}/inativar`, `/reativar` | **Gestor.** Inativa ou reativa a peça |
| GET | `/api/movimentacoes?pecaId=&tipo=&de=&ate=&usuario=` | Histórico de movimentações (auditoria) |
| GET | `/api/movimentacoes/usuarios` | Usuários que aparecem no histórico (para o filtro) |
| GET / POST | `/api/vendas` | Lista / cria venda (`finalizar: true`) ou orçamento (`finalizar: false`) |
| POST | `/api/vendas/{id}/finalizar` | Converte orçamento em venda |
| POST | `/api/vendas/{id}/cancelar` | Cancela orçamento; em venda finalizada, devolve tudo (**Gestor**, com `motivo`) |
| POST | `/api/vendas/{id}/devolucoes` | **Gestor.** Devolução parcial (`{ itens: [{ pecaId, quantidade }], motivo }`) |
| GET | `/api/relatorios?de=&ate=` | **Gestor.** Vendas por período, maior giro, baixa rotatividade e estoque valorizado |
| GET | `/api/reposicao` | Sugestão de compra e itens sem giro |
| GET / POST | `/api/compras` | Lista / gera pedidos de compra |
| POST | `/api/compras/{id}/receber`, `/cancelar` | Recebe NF-e (entrada no estoque) ou cancela |
| GET | `/api/clientes`, `/api/fornecedores` | Cadastros de apoio |
