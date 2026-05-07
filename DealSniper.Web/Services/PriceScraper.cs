using DealSniper.Web.Models;
using Microsoft.Playwright;
using System.Globalization;

namespace DealSniper.Web.Services
{
    public class PriceScraper
    {
        /// <summary>
        /// Método especializado para Iryo (Scraping de Sigilo)
        /// </summary>
        public async Task<List<TravelOption>> GetIryoTravelsAsync(string url)
        {
            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = false,
                Args = new[] { "--disable-blink-features=AutomationControlled" }
            });

            var context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36",
                ViewportSize = new ViewportSize { Width = 1440, Height = 2000 } // Ventana más alta
            });

            var page = await context.NewPageAsync();
            await page.AddInitScriptAsync("Object.defineProperty(navigator, 'webdriver', {get: () => undefined})");

            var options = new List<TravelOption>();

            try
            {
                await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 90000 });

                // 1. ACEPTAR COOKIES
                try
                {
                    var acceptBtn = page.Locator("button:has-text('ACEPTAR TODAS')");
                    await acceptBtn.WaitForAsync(new LocatorWaitForOptions { Timeout = 10000 });
                    await acceptBtn.ClickAsync();
                }
                catch { }

                // 2. SCROLL AGRESIVO: Bajamos 5 veces para cargar TODA la parrilla de trenes
                for (int i = 0; i < 5; i++)
                {
                    await page.EvaluateAsync("window.scrollBy(0, 1000)");
                    await page.WaitForTimeoutAsync(1000);
                }

                // 3. CAPTURA MASIVA DE PRECIOS
                // Buscamos todos los elementos que contengan el símbolo € en toda la página
                var priceElements = await page.QuerySelectorAllAsync("span:has-text('€'), .price-value, [class*='price']");

                foreach (var pEl in priceElements)
                {
                    var pText = await pEl.InnerTextAsync();

                    // Buscamos la hora asociada a ese precio subiendo al contenedor del tren
                    var card = await pEl.QuerySelectorAsync("xpath=./ancestor::*[contains(@class, 'travel') or contains(@class, 'item') or contains(@class, 'card')][1]");

                    if (card != null && !string.IsNullOrEmpty(pText) && pText.Contains("€"))
                    {
                        var timeEl = await card.QuerySelectorAsync(".departure-time, [class*='time'], span:has-text(':')");
                        var tText = timeEl != null ? await timeEl.InnerTextAsync() : "S/H";

                        // Limpieza de precio
                        var cleanPrice = new string(pText.Where(c => char.IsDigit(c) || c == ',').ToArray()).Replace(',', '.');

                        if (decimal.TryParse(cleanPrice, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal price) && price > 5)
                        {
                            options.Add(new TravelOption { DepartureTime = tText.Trim(), Price = price });
                            Console.WriteLine($"   -> 🕵️ Encontrado: {tText.Trim()} a {price}€");
                        }
                    }
                }
                Console.WriteLine($"--- 🛰️ TOTAL DE TARIFAS ENCONTRADAS: {options.Count} ---");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"--- ⚠️ ERROR: {ex.Message} ---");
            }
            return options;
        }

        /// <summary>
        /// Método genérico para Amazon y otras tiendas (Selector CSS)
        /// </summary>
        public async Task<decimal?> GetPriceAsync(string url, string selector)
        {
            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = false, // Cámbialo a true cuando veas que ya funciona
                Args = new[] { "--disable-blink-features=AutomationControlled" } // Camuflaje anti-bot
            });

            var context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36"
            });

            var page = await context.NewPageAsync();

            // HACK: Borramos la huella de Playwright para que Amazon no nos bloquee
            await page.AddInitScriptAsync("Object.defineProperty(navigator, 'webdriver', {get: () => undefined})");

            try
            {
                await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60000 });

                var selectors = new[]
                {
                    selector,
                    ".a-price .a-offscreen",
                    ".a-price-whole",
                    ".a-offscreen",
                    "#priceblock_ourprice",
                    "#priceblock_dealprice",
                    "#price_inside_buybox"
                };

                for (var attempt = 1; attempt <= 3; attempt++)
                {
                    await DismissAmazonInterferencesAsync(page);

                    if (await IsAmazonBlockedAsync(page))
                    {
                        Console.WriteLine("--- AMAZON BLOQUEADO (CAPTCHA/LOGIN) ---");
                        return null;
                    }

                    var priceText = await ReadFirstPriceTextAsync(page, selectors);
                    if (!string.IsNullOrWhiteSpace(priceText))
                    {
                        var cleanPrice = new string(priceText.Where(c => char.IsDigit(c) || c == ',' || c == '.').ToArray());
                        if (cleanPrice.Contains(",") && cleanPrice.Contains(".")) cleanPrice = cleanPrice.Replace(".", "");
                        cleanPrice = cleanPrice.Replace(',', '.');

                        if (decimal.TryParse(cleanPrice, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal result))
                        {
                            Console.WriteLine($"--- PRECIO AMAZON CAPTURADO: {result}EUR ---");
                            return result;
                        }
                    }

                    await page.Mouse.WheelAsync(0, 800);
                    await page.WaitForTimeoutAsync(1800);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"--- ERROR EN AMAZON: {ex.Message} ---");
            }
            return null;
        }

        private async Task DismissAmazonInterferencesAsync(IPage page)
        {
            var cookieSelectors = new[]
            {
                "#sp-cc-accept",
                "input[name='accept']",
                "button:has-text('Aceptar')",
                "button:has-text('Accept')"
            };

            foreach (var selector in cookieSelectors)
            {
                var button = page.Locator(selector).First;
                if (await button.CountAsync() > 0 && await button.IsVisibleAsync())
                {
                    await button.ClickAsync(new LocatorClickOptions { Timeout = 1500 });
                    await page.WaitForTimeoutAsync(500);
                    break;
                }
            }

            var continueShoppingSelectors = new[]
            {
                "a:has-text('Seguir comprando')",
                "a:has-text('Continuar comprando')",
                "a:has-text('Continue shopping')",
                "button:has-text('Seguir comprando')",
                "button:has-text('Continue shopping')"
            };

            foreach (var selector in continueShoppingSelectors)
            {
                var button = page.Locator(selector).First;
                if (await button.CountAsync() > 0 && await button.IsVisibleAsync())
                {
                    await button.ClickAsync(new LocatorClickOptions { Timeout = 1500 });
                    await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                    await page.WaitForTimeoutAsync(800);
                    break;
                }
            }
        }

        private static async Task<string?> ReadFirstPriceTextAsync(IPage page, IEnumerable<string> selectors)
        {
            foreach (var selector in selectors.Where(s => !string.IsNullOrWhiteSpace(s)))
            {
                var locator = page.Locator(selector).First;
                if (await locator.CountAsync() == 0 || !await locator.IsVisibleAsync())
                {
                    continue;
                }

                var text = (await locator.InnerTextAsync()).Trim();
                if (text.Any(char.IsDigit))
                {
                    return text;
                }
            }

            return null;
        }

        private static async Task<bool> IsAmazonBlockedAsync(IPage page)
        {
            var pageText = await page.InnerTextAsync("body");
            var normalized = pageText.ToLowerInvariant();

            return normalized.Contains("introduce los caracteres")
                || normalized.Contains("enter the characters you see")
                || normalized.Contains("iniciar sesion")
                || normalized.Contains("sign in");
        }

        // Bershka
        public async Task<decimal?> GetBershkaPriceAsync(string url, string selector)
        {
            using var playwright = await Playwright.CreateAsync();
            // Busca el método GetBershkaPriceAsync y cambia esto:
            await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = false, // ¡PONLO EN FALSE PARA VER QUÉ HACE!
                Args = new[] { "--disable-blink-features=AutomationControlled" }
            });

            var context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36"
            });

            var page = await context.NewPageAsync();
            await page.AddInitScriptAsync("Object.defineProperty(navigator, 'webdriver', {get: () => undefined})");

            try
            {
                await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 60000 });
                await page.WaitForTimeoutAsync(5000); // Esperamos a que cargue el precio real

                // Usamos el selector específico que tú has puesto en el formulario
                var priceElement = await page.QuerySelectorAsync(selector);

                // Mejora esta parte dentro de GetBershkaPriceAsync:
                if (priceElement != null)
                {
                    var priceText = await priceElement.InnerTextAsync();
                    Console.WriteLine($"--- TEXTO BRUTO ENCONTRADO: {priceText} ---"); // Para que lo veas en consola

                    // Solo nos quedamos con números, comas y puntos
                    var rawDigits = new string(priceText.Where(c => char.IsDigit(c) || c == ',' || c == '.').ToArray());
                    var cleanPrice = rawDigits.Replace(',', '.');

                    if (decimal.TryParse(cleanPrice, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal price))
                    {
                        return price;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"--- ⚠️ ERROR BERSHKA: {ex.Message} ---");
            }
            return null;
        }
    }
}
