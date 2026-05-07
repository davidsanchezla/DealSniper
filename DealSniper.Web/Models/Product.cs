namespace DealSniper.Web.Models
{
    public class Product
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public decimal TargetPrice { get; set; } // El precio que esperas
        public decimal CurrentPrice { get; set; } // El último precio que leyó el bot
        public string CssSelector { get; set; } = string.Empty; // Para que el bot sepa dónde mirar
        public DateTime LastChecked { get; set; }

        // Esto es para que cada producto tenga su lista de precios históricos
        public List<PriceHistory> History { get; set; } = new();

        public virtual ICollection<PriceRecord> PriceHistory { get; set; } = new List<PriceRecord>();

    }
}
