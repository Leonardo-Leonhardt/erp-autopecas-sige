using System.Net;
using System.Net.Http.Json;
using AutoPecas.Api.Data;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AutoPecas.Tests;

/// <summary>Autenticação, perfis de acesso e regras de cadastro pela API real (RF01, RF11).</summary>
public class ApiAcessoTests(WebApplicationFactory<Program> fabrica) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Senha = UsuariosIniciais.SenhaDemonstracao;

    private HttpClient Cliente() => fabrica.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    private async Task<HttpClient> Logado(string login)
    {
        var cliente = Cliente();
        var resposta = await cliente.PostAsJsonAsync("/api/auth/login", new { login, senha = Senha });
        resposta.EnsureSuccessStatusCode();
        return cliente;
    }

    [Fact]
    public async Task Api_exige_login()
    {
        var resposta = await Cliente().GetAsync("/api/pecas");
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Senha_errada_e_recusada()
    {
        var resposta = await Cliente().PostAsJsonAsync("/api/auth/login", new { login = "carlos", senha = "errada123" });
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Theory]
    [InlineData("/api/reposicao")]
    [InlineData("/api/relatorios")]
    [InlineData("/api/usuarios")]
    [InlineData("/api/dashboard")]
    public async Task Vendedor_nao_acessa_telas_do_gestor(string rota)
    {
        var vendedor = await Logado("juliana");
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync(rota)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await vendedor.GetAsync("/api/pecas")).StatusCode);
    }

    [Fact]
    public async Task Gestor_acessa_relatorios()
    {
        var gestor = await Logado("roberto");
        Assert.Equal(HttpStatusCode.OK, (await gestor.GetAsync("/api/relatorios")).StatusCode);
    }

    [Fact]
    public async Task Cadastro_recusa_CPF_invalido()
    {
        var gestor = await Logado("roberto");
        var resposta = await gestor.PostAsJsonAsync("/api/clientes", new { nome = "Teste", documento = "111.111.111-11" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, resposta.StatusCode);
    }

    [Fact]
    public async Task Vendedor_nao_define_desconto_padrao_de_cliente()
    {
        var vendedor = await Logado("juliana");
        var resposta = await vendedor.PostAsJsonAsync("/api/clientes", new { nome = "Oficina X", descontoPercentual = 100 });
        Assert.NotEqual(HttpStatusCode.Created, resposta.StatusCode);
    }
}
