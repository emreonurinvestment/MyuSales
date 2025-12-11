namespace MyuSales.Views
{
    // Grid satır modeli: Database.GetSupplierLoads(...) bununla döner
    public class SupplierLoadRow
    {
        public int Id { get; set; }
        public System.DateTime At { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public string MaterialName { get; set; } = string.Empty;
        public double Tons { get; set; }
        public string Note { get; set; } = string.Empty;
    }
}
