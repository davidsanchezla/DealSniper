using DealSniper.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace DealSniper.Web.Data
{
    public class SniperContext : DbContext
    {

        // 1. El constructor (imprescindible para que lea el appsettings.json)
        public SniperContext(DbContextOptions<SniperContext> options) : base(options) { }

        // 2. Las tablas que queremos que tenga nuestra base de datos
        public DbSet<Product> Products { get; set; }
        public DbSet<PriceRecord> PriceRecords { get; set; }
        public DbSet<PriceHistory> PriceHistory { get; set; }

    }
}
