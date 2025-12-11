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
    public partial class DailySummaryReportView : UserControl
    {
        private class DailySummaryVM
        {
            public string Date { get; set; } = "";
            public double Sales { get; set; }
            public double Payments { get; set; }
            public double Expenses { get; set; }
            public double Net { get; set; }
        }

        public DailySummaryReportView()
        {
            InitializeComponent();
            InitializeFilters();
            LoadData();
        }

        private void InitializeFilters()
        {
            // Yıl listesi (son 5 yıl)
            var currentYear = DateTime.Today.Year;
            for (int i = 0; i < 5; i++)
            {
                CboYear.Items.Add((currentYear - i).ToString());
            }
            CboYear.SelectedIndex = 0;

            // Ay listesi
            var months = new[] { "Tümü", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık" };
            foreach (var month in months)
            {
                CboMonth.Items.Add(month);
            }
            // SelectedIndex 0-12 arası, Month ise 1-12 arası, bu yüzden Month değerini direkt kullanabiliriz
            var currentMonthIndex = DateTime.Today.Month;
            if (currentMonthIndex >= 0 && currentMonthIndex <= 12)
                CboMonth.SelectedIndex = currentMonthIndex;
            else
                CboMonth.SelectedIndex = 0;
        }

        private void Filter_Changed(object sender, SelectionChangedEventArgs e) => LoadData();
        private void Refresh_Click(object sender, RoutedEventArgs e) => LoadData();

        private void QuickFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                var sel = (CboQuick.SelectedItem as ComboBoxItem)?.Content?.ToString()?.Trim().ToLowerInvariant();
                var today = DateTime.Today;
                DateTime from = today, to = today;

                if (sel == "bugün")
                {
                    from = today;
                    to = today;
                }
                else if (sel == "bu hafta")
                {
                    var dayOfWeek = (int)today.DayOfWeek;
                    from = today.AddDays(-dayOfWeek);
                    to = today;
                }
                else if (sel == "bu ay")
                {
                    try
                    {
                        from = new DateTime(today.Year, today.Month, 1);
                        to = today;
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        // Geçersiz tarih, bugünü kullan
                        from = today;
                        to = today;
                    }
                }
                else if (sel == "son 7 gün")
                {
                    from = today.AddDays(-6);
                    to = today;
                }
                else if (sel == "son 30 gün")
                {
                    from = today.AddDays(-29);
                    to = today;
                }
                else return;

                LoadDataForPeriod(from, to);
            }
            catch { /* sessiz */ }
        }

        private void LoadData()
        {
            try
            {
                var selectedYear = CboYear?.SelectedItem?.ToString();
                if (string.IsNullOrEmpty(selectedYear) || !int.TryParse(selectedYear, out var year))
                    year = DateTime.Today.Year;

                // Yıl değerini kontrol et
                if (year < 1 || year > 9999)
                    year = DateTime.Today.Year;

                var monthIndex = CboMonth?.SelectedIndex ?? 0;
                DateTime from, to;

                if (monthIndex == 0)
                {
                    // Tüm yıl
                    try
                    {
                        from = new DateTime(year, 1, 1);
                        to = new DateTime(year, 12, 31);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        // Geçersiz yıl, bugünün yılını kullan
                        year = DateTime.Today.Year;
                        from = new DateTime(year, 1, 1);
                        to = new DateTime(year, 12, 31);
                    }
                }
                else
                {
                    // Seçilen ay
                    // Ay değerini kontrol et
                    int month = monthIndex;
                    if (month < 1 || month > 12) month = 1;

                    try
                    {
                        from = new DateTime(year, month, 1);
                        // Ay sonunu güvenli şekilde hesapla
                        to = new DateTime(year, month, DateTime.DaysInMonth(year, month));
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        // Geçersiz tarih, bugünün tarihini kullan
                        var today = DateTime.Today;
                        from = new DateTime(today.Year, today.Month, 1);
                        to = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));
                    }
                }

                LoadDataForPeriod(from, to);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Veri yüklenirken hata oluştu:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadDataForPeriod(DateTime from, DateTime to)
        {
            var dailySummaries = new List<DailySummaryVM>();
            var current = from;

            while (current <= to)
            {
                string dateStr = current.ToString("yyyy-MM-dd");
                double sales = 0;

                var allSales = Database.GetSales("");
                foreach (var s in allSales)
                {
                    if (s.OrderDate == dateStr) sales += s.TotalAmount;
                }

                var methodSums = Database.GetCashSummary(dateStr, dateStr) ?? new List<Database.MethodSummary>();
                double payments = methodSums.Sum(ms => ms.InAmount);
                double expenses = methodSums.Sum(ms => ms.OutAmount);

                dailySummaries.Add(new DailySummaryVM
                {
                    Date = current.ToString("dd.MM.yyyy"),
                    Sales = sales,
                    Payments = payments,
                    Expenses = expenses,
                    Net = payments - expenses
                });

                current = current.AddDays(1);
            }

            GridDailySummary.ItemsSource = dailySummaries.OrderByDescending(d => d.Date);
        }

        private void ExportToExcel_Click(object sender, RoutedEventArgs e)
        {
            ExcelExportService.ExportDataGridToExcel(GridDailySummary, $"Gunluk_Ozet_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
        }
    }
}
