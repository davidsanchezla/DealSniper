using DealSniper.Web.Data;
using DealSniper.Web.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace DealSniper.Web.Services
{
    public class PriceScannerWorker : BackgroundService
    {
        private readonly IServiceProvider _services;
        private readonly IHubContext<PriceHub> _hubContext;
        private readonly TimeSpan _period = TimeSpan.FromMinutes(90);


        public PriceScannerWorker(IServiceProvider services, IHubContext<PriceHub> hubContext)
        {
            _services = services;
            _hubContext = hubContext;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            Console.WriteLine("--- 🕵️‍♂️ EL CENTINELA HA EMPEZADO SU TURNO ---");

            while (!stoppingToken.IsCancellationRequested)
            {
                using (var scope = _services.CreateScope())
                {
                    var context = scope.ServiceProvider.GetRequiredService<SniperContext>();
                    var monitor = scope.ServiceProvider.GetRequiredService<ProductMonitoringService>();

                    var products = await context.Products.Include(p => p.PriceHistory).ToListAsync();
                    Console.WriteLine($"--- ESCANEANDO {products.Count} OBJETIVOS ---");

                    foreach (var product in products)
                    {
                        await monitor.CheckProductPriceAsync(product, stoppingToken);
                    }

                    await context.SaveChangesAsync();

                    foreach (var product in products)
                    {
                        await _hubContext.Clients.All.SendAsync("PriceUpdated", new
                        {
                            id = product.Id,
                            name = product.Name,
                            currentPrice = product.CurrentPrice,
                            targetPrice = product.TargetPrice,
                            lastChecked = product.LastChecked.ToString("HH:mm")
                        });
                    }
                }
                await Task.Delay(_period, stoppingToken);
            }
        }
    }
}
