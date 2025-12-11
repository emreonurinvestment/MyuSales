using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class ExpensesView : UserControl
    {
        private readonly ObservableCollection<Database.ExpenseRow> _expenses = new();
        private readonly ObservableCollection<Database.LedgerRow> _ledger = new();
        private readonly ObservableCollection<MethodSum> _summary = new();
        private string[] _methods = Array.Empty<string>();

        private sealed class MethodSum
        {
            public string Method { get; set; } = "cash";
            public double InAmount { get; set; }
            public double OutAmount { get; set; }
            public double Net => InAmount - OutAmount;
        }

        public ExpensesView()
        {
            InitializeComponent();

            // Varsayılan: bugün → bugün
            var today = DateTime.Today;
            DpFrom.SelectedDate = today;
            DpTo.SelectedDate = today;

            LoadMethodLists();

            GridExpenses.ItemsSource = _expenses;
            GridLedger.ItemsSource = _ledger;
            GridSummary.ItemsSource = _summary;

            RefreshAll();
        }

        private void LoadMethodLists()
        {
            try
            {
                var list = Database.GetPaymentMethods(null, true);
                _methods = list.Select(x => (x.Name ?? "cash").Trim().ToLowerInvariant())
                               .Distinct()
                               .ToArray();
            }
            catch
            {
                _methods = new[] { "cash", "airtel", "mtn", "bank", "swipe", "pay to sell" };
            }

            CboFilterMethod.ItemsSource = new[] { "all" }.Concat(_methods).ToArray();
            CboFilterMethod.SelectedIndex = 0;
        }

        // Tarih değişince otomatik yenile
        private void DateFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            RefreshAll();
        }


        // Hızlı filtre (1 hafta, 1 ay, 3 ay, 1 yıl, Tümü)
        private void QuickFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                var sel = (CboQuick.SelectedItem as ComboBoxItem)?.Content?.ToString()?.Trim().ToLowerInvariant();
                var today = DateTime.Today;
                DateTime from = today, to = today;

                if (sel == "1 hafta")
                    from = today.AddDays(-6);
                else if (sel == "1 ay")
                    from = today.AddMonths(-1);
                else if (sel == "3 ay")
                    from = today.AddMonths(-3);
                else if (sel == "1 yıl")
                    from = today.AddYears(-1);
                else if (sel == "tümü")
                    from = new DateTime(2000, 1, 1);
                else
                    return;

                DpFrom.SelectedDate = from;
                DpTo.SelectedDate = to;
                RefreshAll();
            }
            catch
            {
                // sessiz düş
            }
        }

        private void RefreshAll()
        {
            var f = DpFrom.SelectedDate ?? DateTime.Today;
            var t = DpTo.SelectedDate ?? DateTime.Today;

            // güvenlik: from <= to
            if (f > t) (f, t) = (t, f);

            var from = f.ToString("yyyy-MM-dd");
            var to = t.ToString("yyyy-MM-dd");

            var methodFilter = (CboFilterMethod.SelectedItem as string) ?? "all";
            var q = (TxtSearch.Text ?? "").Trim();

            _expenses.Clear();
            foreach (var e in Database.GetExpenses(from, to, methodFilter, q))
                _expenses.Add(e);

            _ledger.Clear();
            string? m = methodFilter == "all" ? null : methodFilter;
            foreach (var l in Database.GetCashLedger(from, to, m, q))
                _ledger.Add(l);

            _summary.Clear();
            var methodUniverse = _methods
                .Concat(_ledger.Select(x => (x.Method ?? "cash").Trim().ToLowerInvariant()))
                .Distinct()
                .OrderBy(s => s)
                .ToArray();

            foreach (var meth in methodUniverse)
            {
                var inAmt = _ledger.Where(x => string.Equals((x.Method ?? "cash").Trim(), meth, StringComparison.OrdinalIgnoreCase)
                                            && string.Equals(x.TxType, "IN", StringComparison.OrdinalIgnoreCase))
                                   .Sum(x => x.Amount);

                var outAmt = _ledger.Where(x => string.Equals((x.Method ?? "cash").Trim(), meth, StringComparison.OrdinalIgnoreCase)
                                            && string.Equals(x.TxType, "OUT", StringComparison.OrdinalIgnoreCase))
                                    .Sum(x => x.Amount);

                _summary.Add(new MethodSum { Method = meth, InAmount = inAmt, OutAmount = outAmt });
            }
        }

        private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshAll();

        private void NewExpense_Click(object sender, RoutedEventArgs e)
        {
            var win = new ExpenseDialogWindow() { Owner = Application.Current.MainWindow };
            if (win.ShowDialog() == true) RefreshAll();
        }

        private void DeleteExpense_Click(object sender, RoutedEventArgs e)
        {
            if (GridExpenses.SelectedItem is Database.ExpenseRow row)
            {
                if (MessageBox.Show("Seçili masraf silinsin mi?", "Onay",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

                try
                {
                    Database.DeleteExpense(row.Id);
                    RefreshAll();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Silinemedi:\n" + ex.Message, "Hata",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

}}
