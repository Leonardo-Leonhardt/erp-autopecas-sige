using AutoPecas.Api.Domain;

namespace AutoPecas.Tests;

/// <summary>Regras de estoque da entidade Peca: reserva, baixa, perda, entrada e inativação.</summary>
public class PecaTests
{
    private static Peca NovaPeca(int saldo = 10, decimal custo = 10m)
    {
        var peca = new Peca
        {
            Codigo = "TST-01", Descricao = "Peça de teste", EstoqueMinimo = 2, EstoqueMaximo = 20, PrecoVenda = 20m,
            CadastradaEm = DateTime.Now,
        };
        if (saldo > 0) peca.ReceberEntrada(saldo, custo);
        return peca;
    }

    [Fact]
    public void Reserva_reduz_o_disponivel_mas_nao_o_saldo_fisico()
    {
        var peca = NovaPeca(saldo: 10);
        peca.Reservar(4);
        Assert.Equal(10, peca.Saldo);
        Assert.Equal(6, peca.Disponivel);
    }

    [Fact]
    public void Nao_vende_mais_que_o_disponivel()
    {
        var peca = NovaPeca(saldo: 5);
        peca.Reservar(3);
        var erro = Assert.Throws<RegraNegocioException>(() => peca.BaixarDireto(3, DateTime.Now));
        Assert.Contains("Estoque insuficiente", erro.Message);
    }

    [Fact]
    public void Finalizar_orcamento_converte_reserva_em_baixa()
    {
        var peca = NovaPeca(saldo: 10);
        peca.Reservar(4);
        peca.BaixarReservado(4, DateTime.Now);
        Assert.Equal(6, peca.Saldo);
        Assert.Equal(0, peca.Reservado);
    }

    [Fact]
    public void Entrada_recalcula_o_custo_medio_ponderado()
    {
        var peca = NovaPeca(saldo: 10, custo: 10m);
        peca.ReceberEntrada(10, 20m);
        Assert.Equal(20, peca.Saldo);
        Assert.Equal(15m, peca.CustoMedio);
    }

    [Fact]
    public void Saida_manual_nao_pode_consumir_unidades_reservadas()
    {
        var peca = NovaPeca(saldo: 5);
        peca.Reservar(4);
        Assert.Throws<RegraNegocioException>(() => peca.RegistrarSaidaManual(2));
        peca.RegistrarSaidaManual(1);
        Assert.Equal(4, peca.Saldo);
    }

    [Fact]
    public void Peca_inativa_nao_pode_ser_vendida_nem_reservada()
    {
        var peca = NovaPeca();
        peca.Inativar();
        Assert.Throws<RegraNegocioException>(() => peca.BaixarDireto(1, DateTime.Now));
        Assert.Throws<RegraNegocioException>(() => peca.Reservar(1));
        peca.Reativar();
        peca.BaixarDireto(1, DateTime.Now);
        Assert.Equal(9, peca.Saldo);
    }

    [Fact]
    public void Nao_inativa_peca_com_reserva_em_aberto()
    {
        var peca = NovaPeca();
        peca.Reservar(1);
        Assert.Throws<RegraNegocioException>(() => peca.Inativar());
    }

    [Fact]
    public void Status_reflete_ruptura_e_estoque_minimo()
    {
        var peca = NovaPeca(saldo: 3); // mínimo = 2
        Assert.Equal(StatusEstoque.Normal, peca.StatusEm(DateTime.Now));
        peca.BaixarDireto(1, DateTime.Now);
        Assert.Equal(StatusEstoque.AbaixoMinimo, peca.StatusEm(DateTime.Now)); // atingiu o mínimo (RF08)
        peca.BaixarDireto(1, DateTime.Now);
        Assert.Equal(StatusEstoque.AbaixoMinimo, peca.StatusEm(DateTime.Now));
        peca.BaixarDireto(1, DateTime.Now);
        Assert.Equal(StatusEstoque.Ruptura, peca.StatusEm(DateTime.Now));
    }
}

public class DocumentoFiscalTests
{
    [Theory]
    [InlineData("529.982.247-25", "529.982.247-25")]
    [InlineData("52998224725", "529.982.247-25")]
    [InlineData("12345678000195", "12.345.678/0001-95")]
    public void Aceita_e_formata_documentos_validos(string entrada, string esperado) =>
        Assert.Equal(esperado, DocumentoFiscal.Normalizar(entrada));

    [Theory]
    [InlineData("529.982.247-24")]   // dígito errado
    [InlineData("111.111.111-11")]   // todos iguais
    [InlineData("12.345.678/0001-90")]
    [InlineData("123")]
    public void Recusa_documentos_invalidos(string entrada) =>
        Assert.Throws<RegraNegocioException>(() => DocumentoFiscal.Normalizar(entrada));
}
