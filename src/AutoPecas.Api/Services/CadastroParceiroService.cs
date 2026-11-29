using AutoPecas.Api.Data;
using AutoPecas.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AutoPecas.Api.Services;

/// <summary>Cadastro e consulta de clientes e fornecedores (RF11).</summary>
public class CadastroParceiroService(AppDbContext db)
{
    // ---------- Clientes ----------

    public async Task<List<ClienteDto>> ListarClientesAsync(string? busca, bool apenasAtivos = false)
    {
        var query = db.Clientes.AsNoTracking().AsQueryable();
        if (apenasAtivos) query = query.Where(c => c.Ativo);
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = busca.Trim().ToLower();
            query = query.Where(c =>
                c.Nome.ToLower().Contains(termo) ||
                (c.Documento != null && c.Documento.ToLower().Contains(termo)) ||
                (c.Telefone != null && c.Telefone.ToLower().Contains(termo)));
        }
        var lista = await query.OrderBy(c => c.Id == 1 ? 0 : 1).ThenBy(c => c.Nome).ToListAsync();
        return lista.Select(ClienteDto.De).ToList();
    }

    public async Task<ClienteDto> CriarClienteAsync(ClienteRequest req, bool gestor = true)
    {
        ValidarCliente(req);
        if (req.DescontoPercentual != 0) ExigirGestorParaDesconto(gestor);
        var doc = Documento(req.Documento);
        if (doc is not null && await db.Clientes.AnyAsync(c => c.Documento == doc))
            throw new RegraNegocioException($"Já existe um cliente cadastrado com o documento {doc}.", StatusCodes.Status409Conflict);

        var cliente = new Cliente
        {
            Nome = req.Nome!.Trim(),
            Documento = doc,
            Telefone = Limpar(req.Telefone),
            Email = Limpar(req.Email),
            Endereco = Limpar(req.Endereco),
            DescontoPercentual = req.DescontoPercentual,
            Ativo = req.Ativo ?? true,
        };
        db.Clientes.Add(cliente);
        await db.SaveChangesAsync();
        return ClienteDto.De(cliente);
    }

    public async Task<ClienteDto> AtualizarClienteAsync(int id, ClienteRequest req, bool gestor = true)
    {
        ValidarCliente(req);
        var cliente = await db.Clientes.FindAsync(id)
                      ?? throw RegraNegocioException.NaoEncontrado("Cliente não encontrado.");

        var doc = Documento(req.Documento);
        if (doc is not null && await db.Clientes.AnyAsync(c => c.Id != id && c.Documento == doc))
            throw new RegraNegocioException($"Já existe outro cliente com o documento {doc}.", StatusCodes.Status409Conflict);

        cliente.Nome = req.Nome!.Trim();
        cliente.Documento = doc;
        cliente.Telefone = Limpar(req.Telefone);
        cliente.Email = Limpar(req.Email);
        cliente.Endereco = Limpar(req.Endereco);
        if (req.DescontoPercentual != cliente.DescontoPercentual)
        {
            ExigirGestorParaDesconto(gestor);
            cliente.DescontoPercentual = req.DescontoPercentual;
        }
        if (req.Ativo is bool ativo) cliente.Ativo = ativo;

        await db.SaveChangesAsync();
        return ClienteDto.De(cliente);
    }

    // ---------- Fornecedores ----------

    public async Task<List<FornecedorDto>> ListarFornecedoresAsync(string? busca, bool apenasAtivos = false)
    {
        var query = db.Fornecedores.AsNoTracking().AsQueryable();
        if (apenasAtivos) query = query.Where(f => f.Ativo);
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = busca.Trim().ToLower();
            query = query.Where(f =>
                f.Nome.ToLower().Contains(termo) ||
                (f.Documento != null && f.Documento.ToLower().Contains(termo)) ||
                (f.Telefone != null && f.Telefone.ToLower().Contains(termo)));
        }
        var lista = await query.OrderBy(f => f.Nome).ToListAsync();
        return lista.Select(FornecedorDto.De).ToList();
    }

    public async Task<FornecedorDto> CriarFornecedorAsync(FornecedorRequest req)
    {
        ValidarFornecedor(req);
        var doc = Documento(req.Documento);
        if (doc is not null && await db.Fornecedores.AnyAsync(f => f.Documento == doc))
            throw new RegraNegocioException($"Já existe um fornecedor cadastrado com o documento {doc}.", StatusCodes.Status409Conflict);

        var fornecedor = new Fornecedor
        {
            Nome = req.Nome!.Trim(),
            Documento = doc,
            Telefone = Limpar(req.Telefone),
            Email = Limpar(req.Email),
            Endereco = Limpar(req.Endereco),
            PrazoEntregaDias = req.PrazoEntregaDias,
            Ativo = req.Ativo ?? true,
        };
        db.Fornecedores.Add(fornecedor);
        await db.SaveChangesAsync();
        return FornecedorDto.De(fornecedor);
    }

    public async Task<FornecedorDto> AtualizarFornecedorAsync(int id, FornecedorRequest req)
    {
        ValidarFornecedor(req);
        var fornecedor = await db.Fornecedores.FindAsync(id)
                         ?? throw RegraNegocioException.NaoEncontrado("Fornecedor não encontrado.");

        var doc = Documento(req.Documento);
        if (doc is not null && await db.Fornecedores.AnyAsync(f => f.Id != id && f.Documento == doc))
            throw new RegraNegocioException($"Já existe outro fornecedor com o documento {doc}.", StatusCodes.Status409Conflict);

        fornecedor.Nome = req.Nome!.Trim();
        fornecedor.Documento = doc;
        fornecedor.Telefone = Limpar(req.Telefone);
        fornecedor.Email = Limpar(req.Email);
        fornecedor.Endereco = Limpar(req.Endereco);
        fornecedor.PrazoEntregaDias = req.PrazoEntregaDias;
        if (req.Ativo is bool ativo) fornecedor.Ativo = ativo;

        await db.SaveChangesAsync();
        return FornecedorDto.De(fornecedor);
    }

    private static void ValidarCliente(ClienteRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Nome))
            throw new RegraNegocioException("Informe o nome ou razão social do cliente.");
        if (req.DescontoPercentual is < 0 or > DescontoPadraoMaximo)
            throw new RegraNegocioException($"O desconto padrão deve estar entre 0% e {DescontoPadraoMaximo}%.");
    }

    private static void ValidarFornecedor(FornecedorRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Nome))
            throw new RegraNegocioException("Informe o nome ou razão social do fornecedor.");
        if (req.PrazoEntregaDias < 0)
            throw new RegraNegocioException("O prazo de entrega não pode ser negativo.");
    }

    private static string? Limpar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    /// <summary>Teto do desconto padrão de cliente. Acima disso, o desconto é dado venda a venda pelo gestor.</summary>
    public const decimal DescontoPadraoMaximo = 30m;

    /// <summary>CPF/CNPJ opcional, mas se informado precisa ter dígitos verificadores válidos. Grava formatado.</summary>
    private static string? Documento(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : DocumentoFiscal.Normalizar(valor);

    // O desconto padrão vale em toda venda do cliente: se o vendedor pudesse defini-lo, contornaria o limite de desconto.
    private static void ExigirGestorParaDesconto(bool gestor)
    {
        if (!gestor)
            throw new RegraNegocioException(
                "Somente o gestor pode definir o desconto padrão de um cliente.", StatusCodes.Status403Forbidden);
    }
}
