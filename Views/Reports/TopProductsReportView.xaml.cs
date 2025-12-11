using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;
using MyuSales.Services;

namespace MyuSales.Views.Reports
{
    public partial class TopProductsReportView : UserControl
    {
        private class TopProductVM
        {
            public string ProductName { get; set; } = "";
            public double TotalQuantity { get; set; }
            public double TotalRevenue { get; set; }
            public double AveragePrice { get; set; }
        }

        public TopProductsReportView()
        {
            InitializeComponent();
            var today = DateTime.Today;
            DpFrom.SelectedDate = today.AddMonths(-1);
            DpTo.SelectedDate = today;
            LoadData();
        }

        private void DateFilter_Changed(object sender, SelectionChangedEventArgs e) => LoadData();
        private void Filter_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => LoadData();
        private void Refresh_Click(object sender, RoutedEventArgs e) => LoadData();

        private void QuickFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                var sel = (CboQuick.SelectedItem as ComboBoxItem)?.Content?.ToString()?.Trim().ToLowerInvariant();
                var today = DateTime.Today;
                DateTime from = today, to = today;

                if (sel == "1 hafta") from = today.AddDays(-6);
                else if (sel == "1 ay") from = today.AddMonths(-1);
                else if (sel == "3 ay") from = today.AddMonths(-3);
                else if (sel == "1 yıl") from = today.AddYears(-1);
                else return;

                DpFrom.SelectedDate = from;
                DpTo.SelectedDate = to;
                LoadData();
            }
            catch { /* sessiz */ }
        }

        private void LoadData()
        {
            try
            {
                var f = DpFrom?.SelectedDate ?? DateTime.Today.AddMonths(-1);
                var t = DpTo?.SelectedDate ?? DateTime.Today;
                if (f > t) (f, t) = (t, f);

                var allSales = Database.GetSales("");
                var periodSales = new List<Database.SaleRow>();
                foreach (var s in allSales)
                {
                    if (DateTime.TryParseExact(s.OrderDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                               System.Globalization.DateTimeStyles.None, out var od))
                    {
                        if (od >= f && od <= t)
                        {
                            periodSales.Add(s);
                        }
                    }
                }

                // SaleItems kullanarak ürün bazında toplam hesapla
                var productStats = new Dictionary<string, (double qty, double revenue, int count)>();

                foreach (var sale in periodSales)
                {
                    if (sale.Items != null && sale.Items.Count > 0)
                    {
                        foreach (var item in sale.Items)
                        {
                            if (!productStats.ContainsKey(item.ProductName))
                                productStats[item.ProductName] = (0, 0, 0);

                            var current = productStats[item.ProductName];
                            productStats[item.ProductName] = (
                                current.qty + item.Quantity,
                                current.revenue + item.TotalAmount,
                                current.count + 1
                            );
                        }
                    }
                    else
                    {
                        // Legacy: SaleRow'dan direkt al
                        var productName = sale.ProductName;
                        if (!productStats.ContainsKey(productName))
                            productStats[productName] = (0, 0, 0);

                        var current = productStats[productName];
                        productStats[productName] = (
                            current.qty + sale.Quantity,
                            current.revenue + sale.TotalAmount,
                            current.count + 1
                        );
                    }
                }

                // Filtreler
                var productSearch = (TxtProduct?.Text ?? "").Trim().ToLowerInvariant();
                double? minQuantity = null;
                double? minRevenue = null;

                if (!string.IsNullOrWhiteSpace(TxtMinQuantity?.Text))
                {
                    if (double.TryParse(TxtMinQuantity.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var min))
                        minQuantity = min;
                }

                if (!string.IsNullOrWhiteSpace(TxtMinRevenue?.Text))
                {
                    if (double.TryParse(TxtMinRevenue.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var min))
                        minRevenue = min;
                }

                var topProducts = productStats
                    .Select(kvp => new TopProductVM
                    {
                        ProductName = kvp.Key,
                        TotalQuantity = kvp.Value.qty,
                        TotalRevenue = kvp.Value.revenue,
                        AveragePrice = kvp.Value.count > 0 ? kvp.Value.revenue / kvp.Value.count : 0
                    })
                    .Where(p => string.IsNullOrEmpty(productSearch) || p.ProductName.ToLowerInvariant().Contains(productSearch))
                    .Where(p => !minQuantity.HasValue || p.TotalQuantity >= minQuantity.Value)
                    .Where(p => !minRevenue.HasValue || p.TotalRevenue >= minRevenue.Value)
                    .OrderByDescending(p => p.TotalRevenue)
                    .ToList();

                GridTopProducts.ItemsSource = topProducts;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Veri yüklenirken hata oluştu:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportToExcel_Click(object sender, RoutedEventArgs e)
        {
            ExcelExportService.ExportDataGridToExcel(GridTopProducts, $"En_Cok_Satan_Urunler_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
        }
    }
}
