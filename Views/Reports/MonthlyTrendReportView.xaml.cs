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
    public partial class MonthlyTrendReportView : UserControl
    {
        private class MonthlyTrendVM
        {
            public string Month { get; set; } = "";
            public double Sales { get; set; }
            public double Payments { get; set; }
            public double Expenses { get; set; }
            public double Net { get; set; }
        }

        public MonthlyTrendReportView()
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
                CboStartMonth.Items.Add(month);
                CboEndMonth.Items.Add(month);
            }
            CboStartMonth.SelectedIndex = 0;
            CboEndMonth.SelectedIndex = 0;
        }

        private void Filter_Changed(object sender, SelectionChangedEventArgs e) => LoadData();
        private void Refresh_Click(object sender, RoutedEventArgs e) => LoadData();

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

                var startMonthIndex = CboStartMonth?.SelectedIndex ?? 0;
                var endMonthIndex = CboEndMonth?.SelectedIndex ?? 0;

                var trends = new List<MonthlyTrendVM>();
                var today = DateTime.Today;

                // Eğer "Tümü" seçilmişse, son 12 ay göster
                if (startMonthIndex == 0 && endMonthIndex == 0)
                {
                    for (int i = 11; i >= 0; i--)
                    {
                        try
                        {
                            var targetDate = today.AddMonths(-i);
                            var monthStart = new DateTime(targetDate.Year, targetDate.Month, 1);
                            // Ay sonunu güvenli şekilde hesapla
                            var monthEnd = new DateTime(monthStart.Year, monthStart.Month, DateTime.DaysInMonth(monthStart.Year, monthStart.Month));
                            AddMonthTrend(trends, monthStart, monthEnd);
                        }
                        catch (ArgumentOutOfRangeException)
                        {
                            // Geçersiz tarih, bu ayı atla
                            continue;
                        }
                    }
                }
                else
                {
                    // Seçilen ay aralığı
                    int startMonth = startMonthIndex == 0 ? 1 : startMonthIndex;
                    int endMonth = endMonthIndex == 0 ? 12 : endMonthIndex;

                    // Ay değerlerini kontrol et
                    if (startMonth < 1 || startMonth > 12) startMonth = 1;
                    if (endMonth < 1 || endMonth > 12) endMonth = 12;
                    if (startMonth > endMonth) endMonth = startMonth;

                    for (int month = startMonth; month <= endMonth; month++)
                    {
                        try
                        {
                            var monthStart = new DateTime(year, month, 1);
                            // Ay sonunu güvenli şekilde hesapla
                            var monthEnd = new DateTime(year, month, DateTime.DaysInMonth(year, month));
                            AddMonthTrend(trends, monthStart, monthEnd);
                        }
                        catch (ArgumentOutOfRangeException)
                        {
                            // Geçersiz tarih, bu ayı atla
                            continue;
                        }
                    }
                }

                GridMonthlyTrends.ItemsSource = trends;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Veri yüklenirken hata oluştu:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void AddMonthTrend(List<MonthlyTrendVM> trends, DateTime monthStart, DateTime monthEnd)
        {
            string from = monthStart.ToString("yyyy-MM-dd");
            string to = monthEnd.ToString("yyyy-MM-dd");

            double sales = 0;
            var allSales = Database.GetSales("");
            foreach (var s in allSales)
            {
                if (DateTime.TryParseExact(s.OrderDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                           System.Globalization.DateTimeStyles.None, out var od))
                {
                    if (od >= monthStart && od <= monthEnd) sales += s.TotalAmount;
                }
            }

            var methodSums = Database.GetCashSummary(from, to) ?? new List<Database.MethodSummary>();
            double payments = methodSums.Sum(ms => ms.InAmount);
            double expenses = methodSums.Sum(ms => ms.OutAmount);

            trends.Add(new MonthlyTrendVM
            {
                Month = monthStart.ToString("yyyy-MM"),
                Sales = sales,
                Payments = payments,
                Expenses = expenses,
                Net = payments - expenses
            });
        }

        private void ExportToExcel_Click(object sender, RoutedEventArgs e)
        {
            ExcelExportService.ExportDataGridToExcel(GridMonthlyTrends, $"Aylik_Trend_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
        }
    }
}
