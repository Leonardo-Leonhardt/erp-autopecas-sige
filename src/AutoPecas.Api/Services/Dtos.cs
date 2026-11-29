using AutoPecas.Api.Domain;

namespace AutoPecas.Api.Services;

// ---------- Peças ----------

public record PecaDto(
    int Id, string Codigo, string? CodigoFabricante, string Descricao, string Categoria, string Fabricante,
    string Aplicacao, string Localizacao, int? FornecedorId, string? Fornecedor, int? PrazoEntregaDias,
    int Saldo, int Reservado, int Disponivel, int EstoqueMinimo, int EstoqueMaximo,
    decimal CustoMedio, decimal PrecoVenda, DateTime? UltimaVenda, StatusEstoque Status, bool Ativo)
{
    public static PecaDto De(Peca p, DateTime agora) => new(
        p.Id, p.Codigo, p.CodigoFabricante, p.Descricao, p.Categoria, p.Fabricante,
        p.Aplicacao, p.Localizacao, p.FornecedorId, p.Fornecedor?.Nome, p.Fornecedor?.PrazoEntregaDias,
        p.Saldo, p.Reservado, p.Disponivel, p.EstoqueMinimo, p.EstoqueMaximo,
        p.CustoMedio, p.PrecoVenda, p.UltimaVenda, p.StatusEm(agora), p.Ativo);
}

public record PecaDetalheDto(
    PecaDto Peca, int VendidasUltimos30Dias, decimal? CoberturaDias, decimal MargemPercentual, string Curva);

public record PecaRequest(
    string Codigo, string? CodigoFabricante, string Descricao, string Categoria, string Fabricante,
    string Aplicacao, string Localizacao, int? FornecedorId, int EstoqueMinimo, int EstoqueMaximo,
    decimal PrecoVenda, decimal CustoInicial, int SaldoInicial, string? Usuario);

public record ResumoEstoqueDto(int Total, int Ruptura, int AbaixoMinimo, int SemGiro, int Inativas);

public record ListaPecasDto(List<PecaDto> Itens, ResumoEstoqueDto Resumo);

// ---------- Movimentações ----------

public record MovimentacaoDto(
    int Id, DateTime Data, TipoMovimentacao Tipo, int Quantidade, int SaldoApos,
    string? Documento, string? Descricao, string Usuario, int PecaId, string PecaCodigo, string PecaDescricao);

public record AjusteRequest(int SaldoContado, string? Motivo, string? Usuario);

public record MovimentacaoManualRequest(
    string Tipo, int Quantidade, decimal? CustoUnitario, string? Documento, string? Motivo, string? Usuario);

// ---------- Vendas ----------

public record ItemVendaRequest(int PecaId, int Quantidade);

/// <param name="DescontoPercentual">Desconto da venda (RF05). Sem informar, vale o desconto padrão do cliente.</param>
public record NovaVendaRequest(
    int? ClienteId, string? FormaPagamento, string? Usuario, List<ItemVendaRequest>? Itens, bool Finalizar,
    decimal? DescontoPercentual = null);

public record CancelarOuDevolverVendaRequest(string? Motivo, string? Usuario);

/// <summary>Devolução parcial: quais peças e quantas unidades voltam, e o motivo (RF07).</summary>
public record DevolucaoRequest(List<ItemVendaRequest>? Itens, string? Motivo);

public record ItemVendaDto(
    int PecaId, string Codigo, string Descricao, int Quantidade, int QuantidadeDevolvida,
    decimal PrecoUnitario, decimal Subtotal);

public record DevolucaoDto(DateTime Data, string Usuario, string Motivo, int Unidades, decimal Valor);

public record VendaDto(
    int Id, StatusVenda Status, DateTime CriadaEm, DateTime? FinalizadaEm, DateTime? CanceladaOuDevolvidaEm,
    string? MotivoCancelamentoDevolucao, DateTime? ReservaExpiraEm, int? ClienteId, string Cliente,
    string Vendedor, string FormaPagamento, decimal Subtotal, decimal DescontoPercentual, decimal Desconto,
    decimal Total, decimal ValorDevolvido, decimal TotalLiquido,
    List<ItemVendaDto> Itens, List<DevolucaoDto> Devolucoes);

// ---------- Clientes e Fornecedores (RF11) ----------

public record ClienteDto(
    int Id, string Nome, string? Documento, string? Telefone, string? Email, string? Endereco,
    decimal DescontoPercentual, bool Ativo)
{
    public static ClienteDto De(Cliente c) => new(
        c.Id, c.Nome, c.Documento, c.Telefone, c.Email, c.Endereco, c.DescontoPercentual, c.Ativo);
}

public record ClienteRequest(
    string? Nome, string? Documento, string? Telefone, string? Email, string? Endereco,
    decimal DescontoPercentual, bool? Ativo);

public record FornecedorDto(
    int Id, string Nome, string? Documento, string? Telefone, string? Email, string? Endereco,
    int PrazoEntregaDias, bool Ativo)
{
    public static FornecedorDto De(Fornecedor f) => new(
        f.Id, f.Nome, f.Documento, f.Telefone, f.Email, f.Endereco, f.PrazoEntregaDias, f.Ativo);
}

public record FornecedorRequest(
    string? Nome, string? Documento, string? Telefone, string? Email, string? Endereco,
    int PrazoEntregaDias, bool? Ativo);

// ---------- Reposição / compras ----------

public record SugestaoCompraDto(
    int PecaId, string Codigo, string Descricao, string Curva, int Disponivel, int EstoqueMinimo, int EstoqueMaximo,
    decimal MediaMensal, int PontoPedido, int EmPedido, int Sugerido, int? FornecedorId, string? Fornecedor,
    decimal CustoUnitario, decimal CustoTotal, StatusEstoque Status);

public record ExcessoDto(int PecaId, string Codigo, string Descricao, int Saldo, int DiasSemVenda, decimal ValorParado);

public record ReposicaoDto(List<SugestaoCompraDto> Sugestoes, List<ExcessoDto> Excessos, int JanelaDias);

public record NovoPedidoCompraRequest(List<ItemVendaRequest>? Itens, string? Usuario);

public record ReceberCompraRequest(string? NotaFiscal, string? Usuario);

public record ItemCompraDto(int PecaId, string Codigo, string Descricao, int Quantidade, decimal CustoUnitario);

public record PedidoCompraDto(
    int Id, StatusCompra Status, DateTime CriadoEm, DateTime? RecebidoEm, string? NotaFiscal, int FornecedorId,
    string Fornecedor, int PrazoEntregaDias, string Solicitante, decimal Total, List<ItemCompraDto> Itens);

// ---------- Dashboard ----------

public record SerieDiaDto(DateTime Dia, decimal Vendas, int UnidadesBaixadas);

public record AlertaDto(int PecaId, string Codigo, string Descricao, StatusEstoque Status, string Detalhe);

public record DashboardDto(
    decimal VendasHoje, int QtdVendasHoje, decimal VendasOntem, decimal ValorEmEstoque, int SkusAtivos,
    int Rupturas, int AbaixoMinimo, int SemGiro, decimal CapitalParado, int OrcamentosAbertos,
    List<SerieDiaDto> UltimosDias, List<VendaDto> UltimasVendas, List<AlertaDto> Alertas);

// ---------- Acesso (login e gestão de usuários) ----------

public record LoginRequest(string? Login, string? Senha);

public record TrocarSenhaRequest(string? SenhaAtual, string? NovaSenha);

public record UsuarioLogadoDto(int Id, string Nome, string Login, PerfilUsuario Perfil, bool TrocarSenha)
{
    public static UsuarioLogadoDto De(Usuario u) => new(u.Id, u.Nome, u.Login, u.Perfil, u.TrocarSenha);
}

public record UsuarioDto(
    int Id, string Nome, string Login, PerfilUsuario Perfil, bool Ativo, bool TrocarSenha,
    DateTime? UltimoAcesso, bool Bloqueado)
{
    public static UsuarioDto De(Usuario u, DateTime agora) => new(
        u.Id, u.Nome, u.Login, u.Perfil, u.Ativo, u.TrocarSenha, u.UltimoAcesso,
        u.BloqueadoAte is DateTime ate && ate > agora);
}

public record NovoUsuarioRequest(string? Nome, string? Login, PerfilUsuario Perfil, string? Senha);

public record AtualizarUsuarioRequest(string? Nome, PerfilUsuario Perfil, bool Ativo);

public record RedefinirSenhaRequest(string? NovaSenha);

// ---------- Relatórios (RF10) ----------

public record AgrupamentoDto(string Chave, int Vendas, decimal Valor);

public record ResumoVendasDto(
    int QtdVendas, decimal FaturamentoBruto, decimal Descontos, decimal Devolucoes, decimal FaturamentoLiquido,
    decimal CustoMercadorias, decimal LucroBruto, decimal MargemPercentual, decimal TicketMedio,
    int Devolvidas, List<SerieDiaDto> PorDia, List<AgrupamentoDto> PorPagamento, List<AgrupamentoDto> PorVendedor);

public record GiroPecaDto(
    int PecaId, string Codigo, string Descricao, string Categoria, int Vendidas, decimal Receita, int Saldo,
    decimal ValorEmEstoque, int? DiasSemVenda);

public record CategoriaEstoqueDto(string Categoria, int Skus, int Unidades, decimal ValorCusto, decimal ValorVenda);

public record RelatorioDto(
    DateTime De, DateTime Ate, ResumoVendasDto Vendas, List<GiroPecaDto> MaiorGiro, List<GiroPecaDto> BaixaRotatividade,
    List<CategoriaEstoqueDto> EstoqueValorizado);
