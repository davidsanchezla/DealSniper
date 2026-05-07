using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using DealSniper.Web.Data;
using DealSniper.Web.Hubs;
using DealSniper.Web.Models;
using DealSniper.Web.Services;

namespace DealSniper.Web.Controllers
{
    public class ProductsController : Controller
    {
        private readonly SniperContext _context;
        private readonly ProductMonitoringService _monitor;
        private readonly IHubContext<PriceHub> _hubContext;

        public ProductsController(SniperContext context, ProductMonitoringService monitor, IHubContext<PriceHub> hubContext)
        {
            _context = context;
            _monitor = monitor;
            _hubContext = hubContext;
        }

        // GET: Products
        public async Task<IActionResult> Index()
        {
            // El .Include(p => p.PriceHistory) es el cable que conecta los datos
            var products = await _context.Products
                .Include(p => p.PriceHistory)
                .ToListAsync();

            return View(products);
        }

        // GET: Products/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var product = await _context.Products
                .FirstOrDefaultAsync(m => m.Id == id);
            if (product == null)
            {
                return NotFound();
            }

            return View(product);
        }

        // GET: Products/Create
        public IActionResult Create()
        {
            return View();
        }

        // POST: Products/Create
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Id,Name,Url,TargetPrice,CurrentPrice,CssSelector,LastChecked")] Product product)
        {
            if (ModelState.IsValid)
            {
                _context.Add(product);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(product);
        }

        // GET: Products/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var product = await _context.Products.FindAsync(id);
            if (product == null)
            {
                return NotFound();
            }
            return View(product);
        }

        // POST: Products/Edit/5
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Name,Url,TargetPrice,CurrentPrice,CssSelector,LastChecked")] Product product)
        {
            if (id != product.Id)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(product);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!ProductExists(product.Id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return RedirectToAction(nameof(Index));
            }
            return View(product);
        }

        // GET: Products/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var product = await _context.Products
                .FirstOrDefaultAsync(m => m.Id == id);
            if (product == null)
            {
                return NotFound();
            }

            return View(product);
        }

        // POST: Products/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var product = await _context.Products.FindAsync(id);
            if (product != null)
            {
                _context.Products.Remove(product);
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        private bool ProductExists(int id)
        {
            return _context.Products.Any(e => e.Id == id);
        }

        [HttpPost]
        public async Task<IActionResult> CheckPrice(int id)
        {
            var product = await _context.Products
                            .Include(p => p.PriceHistory)
                            .FirstOrDefaultAsync(m => m.Id == id);
            if (product == null) return NotFound();

            await _monitor.CheckProductPriceAsync(product);

            _context.Update(product);
            await _context.SaveChangesAsync();

            await _hubContext.Clients.All.SendAsync("PriceUpdated", new
            {
                id = product.Id,
                name = product.Name,
                currentPrice = product.CurrentPrice,
                targetPrice = product.TargetPrice,
                lastChecked = product.LastChecked.ToString("HH:mm")
            });

            return RedirectToAction(nameof(Index));
        }
    }
}
