# Testes

> Testes automatizados do projeto (xUnit)

Na raiz do repositório:

```bash
dotnet test
```

| Arquivo | O que verifica |
|---|---|
| `PecaTests.cs` | Regras de estoque da peça: reserva, venda acima do disponível, custo médio, saída manual, inativação, status (ruptura/mínimo atingido) e validação de CPF/CNPJ |
| `VendaServiceTests.cs` | Integração vendas ↔ estoque: baixa automática, reserva e sua expiração, desconto e limite do vendedor, peça inativa, devolução total e parcial (só gestor) |
| `ApiAcessoTests.cs` | API real: login obrigatório, senha errada, vendedor bloqueado nas rotas do gestor, CPF inválido recusado, vendedor sem poder definir desconto padrão de cliente |
