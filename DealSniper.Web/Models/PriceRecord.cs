namespace DealSniper.Web.Models
{
    public class PriceRecord
    {
        public int Id { get; set; }
        public int ProductId { get; set; } // Relación con el producto
        public decimal Price { get; set; }
        public DateTime Date { get; set; }
    }
}