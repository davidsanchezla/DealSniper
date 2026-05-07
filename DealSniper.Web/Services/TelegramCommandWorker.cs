using System.Collections.Concurrent;
using DealSniper.Web.Data;
using DealSniper.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace DealSniper.Web.Services;

public class TelegramCommandWorker : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<TelegramCommandWorker> _logger;
    private long _nextUpdateOffset;
    private readonly ConcurrentDictionary<long, PendingDeleteSelection> _pendingDeletes = new();

    public TelegramCommandWorker(IServiceProvider serviceProvider, ILogger<TelegramCommandWorker> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var telegram = scope.ServiceProvider.GetRequiredService<TelegramService>();

                var updates = await telegram.GetUpdatesAsync(_nextUpdateOffset, stoppingToken);

                foreach (var update in updates)
                {
                    _nextUpdateOffset = update.UpdateId + 1;
                    await ProcessUpdateAsync(scope.ServiceProvider, telegram, update, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while processing Telegram commands");
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }
    }

    private async Task ProcessUpdateAsync(IServiceProvider services, TelegramService telegram, TelegramService.TelegramUpdate update, CancellationToken cancellationToken)
    {
        var chatId = update.Message?.Chat?.Id;
        var rawText = update.Message?.Text?.Trim();

        if (!chatId.HasValue || string.IsNullOrWhiteSpace(rawText))
        {
            return;
        }

        CleanupExpiredDeletes();

        if (_pendingDeletes.TryGetValue(chatId.Value, out var pendingDelete) && int.TryParse(rawText, out var selection))
        {
            await ResolveDeleteSelectionAsync(services, telegram, chatId.Value, pendingDelete, selection, cancellationToken);
            return;
        }

        if (rawText.StartsWith("/add", StringComparison.OrdinalIgnoreCase))
        {
            await HandleAddCommandAsync(services, telegram, chatId.Value, rawText, cancellationToken);
            return;
        }

        if (rawText.StartsWith("/delete", StringComparison.OrdinalIgnoreCase))
        {
            await HandleDeleteCommandAsync(services, telegram, chatId.Value, cancellationToken);
        }
    }

    private async Task HandleAddCommandAsync(IServiceProvider services, TelegramService telegram, long chatId, string commandText, CancellationToken cancellationToken)
    {
        if (!TryParseAddCommand(commandText, out var name, out var url, out var targetPrice, out var parseError))
        {
            await telegram.SendMessageAsync(chatId.ToString(),
                parseError + "\n\nFormato: /add nombre | url | objetivo", cancellationToken);
            return;
        }

        var context = services.GetRequiredService<SniperContext>();
        var product = new Product
        {
            Name = name,
            Url = url,
            TargetPrice = targetPrice,
            CurrentPrice = 0,
            CssSelector = string.Empty,
            LastChecked = DateTime.MinValue
        };

        context.Products.Add(product);
        await context.SaveChangesAsync(cancellationToken);

        await telegram.SendMessageAsync(chatId.ToString(),
            $"Producto añadido:\n#{product.Id} {product.Name}\nObjetivo: {product.TargetPrice}€", cancellationToken);
    }

    private async Task HandleDeleteCommandAsync(IServiceProvider services, TelegramService telegram, long chatId, CancellationToken cancellationToken)
    {
        var context = services.GetRequiredService<SniperContext>();
        var products = await context.Products
            .OrderBy(p => p.Id)
            .Select(p => new ProductListItem(p.Id, p.Name))
            .ToListAsync(cancellationToken);

        if (products.Count == 0)
        {
            await telegram.SendMessageAsync(chatId.ToString(), "No hay productos para eliminar.", cancellationToken);
            return;
        }

        _pendingDeletes[chatId] = new PendingDeleteSelection(products, DateTime.UtcNow.AddMinutes(5));

        var numberedList = string.Join("\n", products.Select((p, index) => $"{index + 1}. {p.Name} (#{p.Id})"));
        await telegram.SendMessageAsync(chatId.ToString(),
            "Responde con el numero del producto a eliminar:\n\n" + numberedList,
            cancellationToken);
    }

    private async Task ResolveDeleteSelectionAsync(
        IServiceProvider services,
        TelegramService telegram,
        long chatId,
        PendingDeleteSelection pendingDelete,
        int selection,
        CancellationToken cancellationToken)
    {
        if (selection < 1 || selection > pendingDelete.Products.Count)
        {
            await telegram.SendMessageAsync(chatId.ToString(),
                "Numero invalido. Responde con uno de los numeros de la lista.", cancellationToken);
            return;
        }

        var chosen = pendingDelete.Products[selection - 1];
        var context = services.GetRequiredService<SniperContext>();
        var product = await context.Products.FirstOrDefaultAsync(p => p.Id == chosen.Id, cancellationToken);

        if (product is null)
        {
            _pendingDeletes.TryRemove(chatId, out _);
            await telegram.SendMessageAsync(chatId.ToString(), "Ese producto ya no existe.", cancellationToken);
            return;
        }

        context.Products.Remove(product);
        await context.SaveChangesAsync(cancellationToken);
        _pendingDeletes.TryRemove(chatId, out _);

        await telegram.SendMessageAsync(chatId.ToString(), $"Producto eliminado: {product.Name}", cancellationToken);
    }

    private static bool TryParseAddCommand(
        string commandText,
        out string name,
        out string url,
        out decimal targetPrice,
        out string error)
    {
        name = string.Empty;
        url = string.Empty;
        targetPrice = 0;
        error = string.Empty;

        var payload = commandText[4..].Trim();
        var parts = payload.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length != 3)
        {
            error = "No pude leer los datos del comando /add.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(parts[0]))
        {
            error = "El nombre no puede estar vacio.";
            return false;
        }

        if (!Uri.TryCreate(parts[1], UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            error = "La URL no es valida.";
            return false;
        }

        if (!decimal.TryParse(parts[2].Replace(',', '.'), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out targetPrice) || targetPrice <= 0)
        {
            error = "El objetivo de precio no es valido.";
            return false;
        }

        name = parts[0];
        url = parts[1];
        return true;
    }

    private void CleanupExpiredDeletes()
    {
        var now = DateTime.UtcNow;
        var expired = _pendingDeletes.Where(kv => kv.Value.ExpiresAtUtc <= now).Select(kv => kv.Key).ToList();
        foreach (var key in expired)
        {
            _pendingDeletes.TryRemove(key, out _);
        }
    }

    private sealed record PendingDeleteSelection(List<ProductListItem> Products, DateTime ExpiresAtUtc);
    private sealed record ProductListItem(int Id, string Name);
}
