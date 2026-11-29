using Microsoft.EntityFrameworkCore;

namespace AutoPecas.Api.Services;

/// <summary>Parâmetros das regras de venda, lidos da seção "Vendas" do appsettings.json.</summary>
public record RegrasVenda
{
    /// <summary>Por quantas horas um orçamento segura as peças reservadas (RF04).</summary>
    public int ValidadeReservaHoras { get; init; } = 24;
}

/// <summary>
/// Rotina em segundo plano que, a cada minuto, libera as reservas de orçamentos vencidos,
/// devolvendo as peças ao disponível para venda.
/// </summary>
public class ExpiracaoReservasService(IServiceScopeFactory escopos, ILogger<ExpiracaoReservasService> log)
    : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken parar)
    {
        using var timer = new PeriodicTimer(Intervalo);
        do
        {
            try
            {
                using var escopo = escopos.CreateScope();
                var expirados = await escopo.ServiceProvider.GetRequiredService<VendaService>().ExpirarReservasAsync();
                if (expirados > 0) log.LogInformation("{Quantidade} orçamento(s) expirado(s); reservas liberadas.", expirados);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Alguém mexeu no mesmo estoque ao mesmo tempo: tenta de novo no próximo ciclo.
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Falha ao expirar reservas de orçamentos.");
            }
        } while (await timer.WaitForNextTickAsync(parar));
    }
}
