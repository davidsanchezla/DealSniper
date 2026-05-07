namespace DealSniper.Web.Models
{
    public class PriceHistory
    {
        public int Id { get; set; }
        public int ProductId { get; set; } // Relación con el producto
        public decimal Price { get; set; }
        public DateTime DateChecked { get; set; } = DateTime.Now;

    }
}
