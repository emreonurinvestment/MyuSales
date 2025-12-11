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
    public partial class ProductStatsReportView : UserControl
    {
        private class ProductStatsVM
        {
            public string ProductName { get; set; } = "";
            public string Unit { get; set; } = "pcs";
            public double TotalQty { get; set; }
            public double TotalPrice { get; set; }
            public double RemainingQty { get; set; }
            public double RemainingPrice { get; set; }
            public bool IsTotal { get; set; }

            public string TotalQtyWithUnit => (IsTotal && string.IsNullOrEmpty(Unit)) ? "" : FormatQty(TotalQty, Unit);
            public string RemainingQtyWithUnit => (IsTotal && string.IsNullOrEmpty(Unit)) ? "" : FormatQty(RemainingQty, Unit);

            private static string FormatQty(double q, string unit)
            {
                var suffix = string.Equals(unit ?? "", "sqm", StringComparison.OrdinalIgnoreCase) ? "m²" : "x";
                var txt = Math.Abs(q - Math.Round(q)) < 1e-9
                          ? q.ToString("N0", CultureInfo.InvariantCulture)
                          : q.ToString("N2", CultureInfo.InvariantCulture);
                return txt + suffix;
            }
        }

        public ProductStatsReportView()
        {
            InitializeComponent();
            var today = DateTime.Today;
            DpFrom.SelectedDate = today.AddMonths(-1);
            DpTo.SelectedDate = today;
            CboUnit.SelectedIndex = 0;
            LoadData();
        }

        private void Filter_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => LoadData();
        private void UnitFilter_Changed(object sender, SelectionChangedEventArgs e) => LoadData();
        private void DateFilter_Changed(object sender, SelectionChangedEventArgs e) => LoadData();
        private void Refresh_Click(object sender, RoutedEventArgs e) => LoadData();

        private void QuickFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                var sel = (CboQuick.SelectedItem as ComboBoxItem)?.Content?.ToString()?.Trim().ToLowerInvariant();
                var today = DateTime.Today;
                DateTime from = today;

                if (sel == "1 hafta") from = today.AddDays(-6);
                else if (sel == "1 ay") from = today.AddMonths(-1);
                else if (sel == "3 ay") from = today.AddMonths(-3);
                else if (sel == "1 yıl") from = today.AddYears(-1);
                else return;

                DpFrom.SelectedDate = from;
                DpTo.SelectedDate = today;
                LoadData();
            }
            catch { /* sessiz */ }
        }

        private void LoadData()
        {
            try
            {
                // Tarih aralığı
                var f = DpFrom?.SelectedDate ?? DateTime.Today.AddMonths(-1);
                var t = DpTo?.SelectedDate ?? DateTime.Today;
                if (f > t) (f, t) = (t, f);

                // Tüm satışları çek → tarihe göre filtrele
                var sales = Database.GetSales("");
                var periodSales = sales.Where(s =>
                {
                    if (DateTime.TryParseExact(s.OrderDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                               DateTimeStyles.None, out var od))
                        return od >= f && od <= t;
                    return false;
                }).ToList();
                
                // Tüm siparişlerdeki tüm ürünleri al (SelectMany ile düzleştir)
                var allItems = periodSales
                    .Where(s => s.Items != null && s.Items.Count > 0)
                    .SelectMany(s => s.Items)
                    .ToList();
                
                // Ürün adına göre grupla
                var grouped = allItems
                    .GroupBy(item => item.ProductName)
                    .Select(g =>
                    {
                        // ürünün birimi: ilk kayıttan al (tüm satışlarda aynı olmalı)
                        var unit = g.FirstOrDefault()?.Unit ?? "pcs";
                        var items = g.ToList();
                        
                        return new ProductStatsVM
                        {
                            ProductName = g.Key ?? "",
                            Unit = unit,
                            TotalQty = items.Sum(item => item.Quantity),
                            TotalPrice = items.Sum(item => item.TotalAmount),
                            RemainingQty = items.Sum(item => item.RemainingQuantity),
                            RemainingPrice = items.Sum(item => item.RemainingQuantity * item.Price)
                        };
                    })
                    .OrderBy(x => x.ProductName)
                    .ToList();

                // Filtreler
                var productSearch = (TxtProduct?.Text ?? "").Trim().ToLowerInvariant();
                var unitFilter = (CboUnit?.SelectedItem as ComboBoxItem)?.Content?.ToString()?.Trim().ToLowerInvariant();

                if (!string.IsNullOrEmpty(productSearch))
                {
                    grouped = grouped.Where(p => p.ProductName.ToLowerInvariant().Contains(productSearch)).ToList();
                }

                if (!string.IsNullOrEmpty(unitFilter) && unitFilter != "tümü")
                {
                    grouped = grouped.Where(p => string.Equals(p.Unit, unitFilter, StringComparison.OrdinalIgnoreCase)).ToList();
                }

                // Tüm birimler için genel fiyat toplamı (miktar değil, sadece fiyat)
                if (grouped.Count > 0)
                {
                    var allProducts = grouped.Where(p => !p.IsTotal).ToList();
                    if (allProducts.Count > 0)
                    {
                        grouped.Add(new ProductStatsVM
                        {
                            ProductName = "TOPLAM",
                            Unit = "",
                            TotalQty = 0, // Farklı birimler toplanamaz
                            TotalPrice = allProducts.Sum(x => x.TotalPrice),
                            RemainingQty = 0, // Farklı birimler toplanamaz
                            RemainingPrice = allProducts.Sum(x => x.RemainingPrice),
                            IsTotal = true
                        });
                    }
                }

                StatsGrid.ItemsSource = grouped;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Veri yüklenirken hata oluştu:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportToExcel_Click(object sender, RoutedEventArgs e)
        {
            ExcelExportService.ExportDataGridToExcel(StatsGrid, $"Urun_Istatistikleri_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
        }
    }
}
