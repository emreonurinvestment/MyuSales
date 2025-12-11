using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MyuSales.Data;

namespace MyuSales.Views
{
    // Miktar + Unit -> "10m²" / "1000x"
    public class QtyWithSuffixConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            double q = 0;
            if (values.Length > 0 && values[0] != null)
            {
                if (values[0] is double d) q = d;
                else double.TryParse(values[0].ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out q);
            }
            var unit = values.Length > 1 ? values[1]?.ToString() ?? "" : "";
            var suffix = string.Equals(unit, "sqm", StringComparison.OrdinalIgnoreCase) ? "m\u00B2" : "x";

            var txt = Math.Abs(q - Math.Round(q)) < 1e-9
                      ? q.ToString("N0", CultureInfo.InvariantCulture)
                      : q.ToString("N2", CultureInfo.InvariantCulture);

            return txt + suffix;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            // This converter is used for display-only (MultiBinding to format "Qty + Unit").
            // If someone mistakenly sets Mode=TwoWay, we gracefully refuse to push values back.
            // For IMultiValueConverter, return Binding.DoNothing for each target.
            if (targetTypes == null || targetTypes.Length == 0)
                return Array.Empty<object>();
            var arr = new object[targetTypes.Length];
            for (int i = 0; i < arr.Length; i++)
                arr[i] = Binding.DoNothing;
            return arr;
        }
    }

    public partial class HomeView : UserControl
    {
        public HomeView()
        {
            InitializeComponent();
            // Varsayılan dönem: son 1 ay
            DpHFrom.SelectedDate = DateTime.Today.AddMonths(-1);
            DpHTo.SelectedDate = DateTime.Today;
            RefreshHome(); // dönem KPI + son hareketler
        }

        // ====== HOME: Dönem filtresi & KPI & Son hareketler ======
        private void QuickAny_Changed(object sender, SelectionChangedEventArgs e) => RefreshHome();
        private void RefreshHome_Click(object sender, System.Windows.RoutedEventArgs e) => RefreshHome();

        private void QuickFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                var sel = (CboHQuick.SelectedItem as ComboBoxItem)?.Content?.ToString()?.Trim().ToLowerInvariant();
                var today = DateTime.Today;
                DateTime from = today, to = today;

                if (sel == "1 hafta") from = today.AddDays(-6);
                else if (sel == "1 ay") from = today.AddMonths(-1);
                else if (sel == "3 ay") from = today.AddMonths(-3);
                else if (sel == "1 yıl") from = today.AddYears(-1);
                else return;

                DpHFrom.SelectedDate = from;
                DpHTo.SelectedDate = to;
                RefreshHome();
            }
            catch { /* sessiz */ }
        }

        private void RefreshHome()
        {
            var f = DpHFrom?.SelectedDate ?? DateTime.Today.AddMonths(-1);
            var t = DpHTo?.SelectedDate ?? DateTime.Today;
            if (f > t) (f, t) = (t, f);

            string from = f.ToString("yyyy-MM-dd");
            string to = t.ToString("yyyy-MM-dd");

            // Önceki dönem hesaplama (karşılaştırma için)
            var periodDays = (t - f).TotalDays;
            var prevFrom = f.AddDays(-periodDays - 1);
            var prevTo = f.AddDays(-1);
            string prevFromStr = prevFrom.ToString("yyyy-MM-dd");
            string prevToStr = prevTo.ToString("yyyy-MM-dd");

            // KPI'lar (dönem): satış, tahsilat, masraf, net
            double sales = 0, payments = 0, expenses = 0;

            var allSales = Database.GetSales(""); // tarih ile lokalde filtre
            var periodSales = new List<Database.SaleRow>();
            foreach (var s in allSales)
            {
                if (DateTime.TryParseExact(s.OrderDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                           System.Globalization.DateTimeStyles.None, out var od))
                {
                    if (od >= f && od <= t)
                    {
                        sales += s.TotalAmount;
                        periodSales.Add(s);
                    }
                }
            }

            var methodSums = Database.GetCashSummary(from, to) ?? new List<Database.MethodSummary>();
            payments = methodSums.Sum(ms => ms.InAmount);
            expenses = methodSums.Sum(ms => ms.OutAmount);

            // Önceki dönem değerleri (karşılaştırma için)
            double prevSales = 0, prevPayments = 0, prevExpenses = 0;
            foreach (var s in allSales)
            {
                if (DateTime.TryParseExact(s.OrderDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                           System.Globalization.DateTimeStyles.None, out var od))
                {
                    if (od >= prevFrom && od <= prevTo) prevSales += s.TotalAmount;
                }
            }
            var prevMethodSums = Database.GetCashSummary(prevFromStr, prevToStr) ?? new List<Database.MethodSummary>();
            prevPayments = prevMethodSums.Sum(ms => ms.InAmount);
            prevExpenses = prevMethodSums.Sum(ms => ms.OutAmount);

            // KPI'ları güncelle
            if (KpiSalesZmw != null) KpiSalesZmw.Text = "ZMW " + sales.ToString("N0", CultureInfo.InvariantCulture);
            if (KpiPaymentsZmw != null) KpiPaymentsZmw.Text = "ZMW " + payments.ToString("N0", CultureInfo.InvariantCulture);
            if (KpiExpensesZmw != null) KpiExpensesZmw.Text = "ZMW " + expenses.ToString("N0", CultureInfo.InvariantCulture);
            if (KpiNetZmw != null) KpiNetZmw.Text = "ZMW " + (payments - expenses).ToString("N0", CultureInfo.InvariantCulture);

            // Yüzde değişim göstergeleri
            UpdateChangeIndicator(KpiSalesZmwChange, sales, prevSales);
            UpdateChangeIndicator(KpiPaymentsZmwChange, payments, prevPayments);
            UpdateChangeIndicator(KpiExpensesZmwChange, expenses, prevExpenses);
            UpdateChangeIndicator(KpiNetZmwChange, payments - expenses, prevPayments - prevExpenses);

            // Global KPI'lar (tüm satışlar için)
            var allSalesForGlobal = Database.GetSales("");
            var orderCount = allSalesForGlobal.Count;
            var totalZmw = allSalesForGlobal.Sum(s => s.TotalAmount);
            var remainZmw = allSalesForGlobal.Sum(s => s.RemainingBalance);

            if (KpiOrderCount != null) KpiOrderCount.Text = orderCount.ToString("N0", CultureInfo.InvariantCulture);
            if (KpiTotalZmw != null) KpiTotalZmw.Text = "ZMW " + totalZmw.ToString("N0", CultureInfo.InvariantCulture);
            if (KpiRemainZmw != null) KpiRemainZmw.Text = "ZMW " + remainZmw.ToString("N0", CultureInfo.InvariantCulture);

            // Global KPI'lar için önceki dönem karşılaştırması (son 1 ay vs önceki 1 ay)
            var today = DateTime.Today;
            var lastMonthStart = new DateTime(today.Year, today.Month, 1).AddMonths(-1);
            var lastMonthEnd = new DateTime(today.Year, today.Month, 1).AddDays(-1);
            var prevMonthStart = lastMonthStart.AddMonths(-1);
            var prevMonthEnd = lastMonthStart.AddDays(-1);

            double prevOrderCount = 0, prevTotalZmw = 0, prevRemainZmw = 0;
            foreach (var s in allSalesForGlobal)
            {
                if (DateTime.TryParseExact(s.OrderDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                           System.Globalization.DateTimeStyles.None, out var od))
                {
                    if (od >= prevMonthStart && od <= prevMonthEnd)
                    {
                        prevOrderCount++;
                        prevTotalZmw += s.TotalAmount;
                        prevRemainZmw += s.RemainingBalance;
                    }
                }
            }

            UpdateChangeIndicator(KpiOrderCountChange, orderCount, prevOrderCount);
            UpdateChangeIndicator(KpiTotalZmwChange, totalZmw, prevTotalZmw);
            UpdateChangeIndicator(KpiRemainZmwChange, remainZmw, prevRemainZmw);

            // Yeni raporları yükle
            LoadStatusSummaries(periodSales);
            LoadPaymentMethodDetails(methodSums);

            // Son kasa hareketleri (10)
            try
            {
                var items = Database.GetCashLedger(from, to, null, null)
                                    .Take(10)
                                    .ToList();
                if (GridHomeLedger != null) GridHomeLedger.ItemsSource = items;
            }
            catch { /* sessiz */ }
        }

        private void UpdateChangeIndicator(System.Windows.Controls.TextBlock? tb, double current, double previous)
        {
            if (tb == null) return;
            if (Math.Abs(previous) < 0.01)
            {
                tb.Text = "";
                tb.Visibility = System.Windows.Visibility.Collapsed;
                return;
            }

            var change = ((current - previous) / previous) * 100;
            var sign = change >= 0 ? "+" : "";
            tb.Text = $"{sign}{change:F1}%";
            tb.Foreground = change >= 0 ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(239, 68, 68));
            tb.Visibility = System.Windows.Visibility.Visible;
        }

        private void LoadStatusSummaries(List<Database.SaleRow> sales)
        {
            var deliveryNone = sales.Count(s => s.DeliveryStatus == Database.DeliveryStatus.None);
            var deliveryPartial = sales.Count(s => s.DeliveryStatus == Database.DeliveryStatus.Partial);
            var deliveryComplete = sales.Count(s => s.DeliveryStatus == Database.DeliveryStatus.Complete);
            var deliveryOver = sales.Count(s => s.DeliveryStatus == Database.DeliveryStatus.Over);

            var paymentNone = sales.Count(s => s.PaymentStatus == Database.PaymentStatus.None);
            var paymentPartial = sales.Count(s => s.PaymentStatus == Database.PaymentStatus.Partial);
            var paymentComplete = sales.Count(s => s.PaymentStatus == Database.PaymentStatus.Complete);
            var paymentOver = sales.Count(s => s.PaymentStatus == Database.PaymentStatus.Over);

            if (StatusDeliveryNone != null) StatusDeliveryNone.Text = deliveryNone.ToString("N0", CultureInfo.InvariantCulture);
            if (StatusDeliveryPartial != null) StatusDeliveryPartial.Text = deliveryPartial.ToString("N0", CultureInfo.InvariantCulture);
            if (StatusDeliveryComplete != null) StatusDeliveryComplete.Text = deliveryComplete.ToString("N0", CultureInfo.InvariantCulture);
            if (StatusDeliveryOver != null) StatusDeliveryOver.Text = deliveryOver.ToString("N0", CultureInfo.InvariantCulture);

            if (StatusPaymentNone != null) StatusPaymentNone.Text = paymentNone.ToString("N0", CultureInfo.InvariantCulture);
            if (StatusPaymentPartial != null) StatusPaymentPartial.Text = paymentPartial.ToString("N0", CultureInfo.InvariantCulture);
            if (StatusPaymentComplete != null) StatusPaymentComplete.Text = paymentComplete.ToString("N0", CultureInfo.InvariantCulture);
            if (StatusPaymentOver != null) StatusPaymentOver.Text = paymentOver.ToString("N0", CultureInfo.InvariantCulture);
        }

        private void LoadPaymentMethodDetails(List<Database.MethodSummary> methodSums)
        {
            if (GridPaymentMethods != null)
            {
                GridPaymentMethods.ItemsSource = methodSums.OrderByDescending(m => m.Net);
            }
        }

    }
}
