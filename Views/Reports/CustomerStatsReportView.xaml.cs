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
    public partial class CustomerStatsReportView : UserControl
    {
        private class CustomerStatsVM
        {
            public string CustomerName { get; set; } = "";
            public int OrderCount { get; set; }
            public double TotalSales { get; set; }
            public double AverageOrder { get; set; }
        }

        public CustomerStatsReportView()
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

                // Filtreler
                var customerSearch = (TxtCustomer?.Text ?? "").Trim().ToLowerInvariant();
                int? minOrderCount = null;
                double? minSales = null;

                if (!string.IsNullOrWhiteSpace(TxtMinOrderCount?.Text))
                {
                    if (int.TryParse(TxtMinOrderCount.Text.Trim(), out var min))
                        minOrderCount = min;
                }

                if (!string.IsNullOrWhiteSpace(TxtMinSales?.Text))
                {
                    if (double.TryParse(TxtMinSales.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var min))
                        minSales = min;
                }

                var customerStats = periodSales
                    .GroupBy(s => s.CustomerName)
                    .Select(g => new CustomerStatsVM
                    {
                        CustomerName = g.Key ?? "",
                        OrderCount = g.Count(),
                        TotalSales = g.Sum(s => s.TotalAmount),
                        AverageOrder = g.Average(s => s.TotalAmount)
                    })
                    .Where(c => string.IsNullOrEmpty(customerSearch) || c.CustomerName.ToLowerInvariant().Contains(customerSearch))
                    .Where(c => !minOrderCount.HasValue || c.OrderCount >= minOrderCount.Value)
                    .Where(c => !minSales.HasValue || c.TotalSales >= minSales.Value)
                    .OrderByDescending(c => c.TotalSales)
                    .ToList();

                GridCustomerStats.ItemsSource = customerStats;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Veri yüklenirken hata oluştu:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportToExcel_Click(object sender, RoutedEventArgs e)
        {
            ExcelExportService.ExportDataGridToExcel(GridCustomerStats, $"Musteri_Istatistikleri_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
        }
    }
}
