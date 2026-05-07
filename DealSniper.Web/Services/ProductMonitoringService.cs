using DealSniper.Web.Data;
using DealSniper.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace DealSniper.Web.Services;

public class ProductMonitoringService
{
    private readonly SniperContext _context;
    private readonly PriceScraper _scraper;
    private readonly TelegramService _telegram;

    public ProductMonitoringService(SniperContext context, PriceScraper scraper, TelegramService telegram)
    {
        _context = context;
        _scraper = scraper;
        _telegram = telegram;
    }

    public async Task<decimal?> CheckProductPriceAsync(Product product, CancellationToken cancellationToken = default)
    {
        var newPrice = await FetchPriceAsync(product);
        product.LastChecked = DateTime.Now;

        if (!newPrice.HasValue)
        {
            return null;
        }

        var minHistoric = product.PriceHistory.Any()
            ? product.PriceHistory.Min(h => h.Price)
            : decimal.MaxValue;

        product.CurrentPrice = newPrice.Value;
        _context.PriceRecords.Add(new PriceRecord
        {
            ProductId = product.Id,
            Price = newPrice.Value,
            Date = DateTime.Now
        });

        if (newPrice.Value <= product.TargetPrice)
        {
            var title = newPrice.Value < minHistoric
                ? "🏆 !NUEVO RECORD HISTORICO! 🏆"
                : "🎯 !OBJETIVO CAZADO!";

            var message = $"{title}\n\n" +
                          $"📦 {product.Name}\n" +
                          $"💰 Precio actual: {newPrice.Value}€\n" +
                          $"🎯 Tu objetivo era: {product.TargetPrice}€\n" +
                          $"🔗 {product.Url}";

            await _telegram.SendAlertAsync(message, cancellationToken);
        }

        return newPrice;
    }

    private async Task<decimal?> FetchPriceAsync(Product product)
    {
        if (product.Url.Contains("iryo.eu", StringComparison.OrdinalIgnoreCase))
        {
            var iryoOptions = await _scraper.GetIryoTravelsAsync(product.Url);
            return iryoOptions != null && iryoOptions.Any() ? iryoOptions.Min(o => o.Price) : null;
        }

        if (product.Url.Contains("bershka.com", StringComparison.OrdinalIgnoreCase))
        {
            return await _scraper.GetBershkaPriceAsync(product.Url, product.CssSelector);
        }

        return await _scraper.GetPriceAsync(product.Url, product.CssSelector);
    }
}
