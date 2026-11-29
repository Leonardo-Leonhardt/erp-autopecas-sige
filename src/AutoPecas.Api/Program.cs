using System.Text.Json.Serialization;
using AutoPecas.Api.Data;
using AutoPecas.Api.Endpoints;
using AutoPecas.Api.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Sem string de conexão, a aplicação sobe com banco em memória e dados de demonstração.
var conexaoMySql = builder.Configuration.GetConnectionString("MySql");
builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (string.IsNullOrWhiteSpace(conexaoMySql))
        options.UseInMemoryDatabase("autopecas");
    else
        options.UseMySql(conexaoMySql, new MySqlServerVersion(new Version(8, 0, 36)));
});

builder.Services.AddScoped<VendaService>();
builder.Services.AddScoped<EstoqueService>();
builder.Services.AddScoped<ReposicaoService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UsuarioService>();
builder.Services.AddScoped<CadastroParceiroService>();
builder.Services.AddScoped<RelatorioService>();

// Validade da reserva dos orçamentos (RF04) e rotina que libera as reservas vencidas a cada minuto.
builder.Services.AddSingleton(builder.Configuration.GetSection("Vendas").Get<RegrasVenda>() ?? new RegrasVenda());
builder.Services.AddHostedService<ExpiracaoReservasService>();
builder.Services.AddAutenticacao(builder.Configuration);

builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    DadosIniciais.Popular(db);
    UsuariosIniciais.Popular(db, app.Configuration, app.Environment, app.Logger);
}

// Com Seguranca:ExigirHttps=true (produção), força HTTPS e marca o cookie de sessão como Secure.
if (app.Configuration.GetValue<bool>("Seguranca:ExigirHttps"))
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseTratamentoDeErros();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseExigirTrocaDeSenha();
app.UseAuthorization();
app.MapApi();

app.Run();

/// <summary>Exposto para os testes de integração.</summary>
public partial class Program;
