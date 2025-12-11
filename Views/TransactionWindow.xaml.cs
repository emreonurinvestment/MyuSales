#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MyuSales.Data;

namespace MyuSales.Views
{
    public partial class TransactionWindow : Window
    {
        public event Action<int>? Changed;
        private void RaiseChanged() { try { Changed?.Invoke(_saleId); } catch { } }

        private readonly int _saleId;
        private readonly ObservableCollection<PayRow> _pays = new();
        private readonly ObservableCollection<DelRow> _dels = new();
        private readonly ObservableCollection<OrderDetailRow> _orderDetails = new();
        private readonly ObservableCollection<OrderDetailRow> _remainingDeliveries = new();

        // Liste modelleri (NOT: sadece Note eklendi)
        private sealed class PayRow
        {
            public int Id { get; set; }
            public double Amount { get; set; }
            public string Method { get; set; } = "cash";
            public string Date { get; set; } = "";
            public string? Note { get; set; }
        }

        private sealed class DelRow
        {
            public int Id { get; set; }
            public double Qty { get; set; }
            public string Date { get; set; } = "";
            public string? Note { get; set; }
            public int? SaleItemId { get; set; }
            public string ProductName { get; set; } = "";
        }

        private sealed class OrderDetailRow
        {
            public string ProductName { get; set; } = "";
            public double Quantity { get; set; }
            public string Unit { get; set; } = "";
            public string QuantityDisplay { get; set; } = "";
            public double Price { get; set; }
            public double TotalAmount { get; set; }
            public double DeliveredQuantity { get; set; }
            public string DeliveredQuantityDisplay { get; set; } = "";
            public double RemainingQuantity { get; set; }
            public string RemainingQuantityDisplay { get; set; } = "";
            public string DeliverySummaryText { get; set; } = "";
            public Brush BackgroundColor { get; set; } = Brushes.Transparent;
            public int SaleItemId { get; set; }
        }

        public TransactionWindow()
        {
            InitializeComponent();
            _saleId = 0;
            InitUi();
        }

        public TransactionWindow(int saleId)
        {
            InitializeComponent();
            _saleId = saleId;
            InitUi();
        }

        private void InitUi()
        {
            GridPayments.ItemsSource = _pays;
            GridDeliveries.ItemsSource = _dels;
            if (GridOrderDetails != null)
                GridOrderDetails.ItemsSource = _orderDetails;
            if (GridPaymentHistory != null)
                GridPaymentHistory.ItemsSource = _pays;
            if (GridDeliveryHistory != null)
                GridDeliveryHistory.ItemsSource = _dels;
            if (ItemsRemainingDeliveries != null)
                ItemsRemainingDeliveries.ItemsSource = _remainingDeliveries;

            if (!DpPayDate.SelectedDate.HasValue) DpPayDate.SelectedDate = DateTime.Today;
            if (!DpDelivDate.SelectedDate.HasValue) DpDelivDate.SelectedDate = DateTime.Today;

            LoadPaymentMethodsFromSettings();   // combobox'ı AYARLAR'dan doldur (varsayılan: cash)

            LoadDeliveryProducts();  // Teslimat ürün listesini yükle

            LoadLists();

            GridPayments.SelectionChanged += (_, __) => UpdatePaymentNoteViewFromSelection();
            GridDeliveries.SelectionChanged += (_, __) => UpdateDeliveryNoteViewFromSelection();
        }

        private void LoadDeliveryProducts()
        {
            if (CboDeliveryProduct == null || _saleId <= 0) return;

            var items = Database.GetSaleItems(_saleId);
            CboDeliveryProduct.ItemsSource = items;
            CboDeliveryProduct.DisplayMemberPath = "ProductName";
            CboDeliveryProduct.SelectedValuePath = "Id";
        }

        /// <summary>
        /// Ayarlar ▸ Ödeme Yöntemleri tablosundan aktif yöntemleri okur.
        /// Olmazsa Payments DISTINCT, o da yoksa "cash".
        /// DOLDURDUKTAN SONRA varsayılan olarak "cash" seçer.
        /// </summary>
        private void LoadPaymentMethodsFromSettings()
        {
            var list = new System.Collections.Generic.List<string>();

            try
            {
                // Önce PaymentMethods tablosundan aktif yöntemleri çek
                var paymentMethods = Database.GetPaymentMethods(null, true);
                foreach (var pm in paymentMethods)
                {
                    if (!string.IsNullOrWhiteSpace(pm.Name))
                    {
                        list.Add(pm.Name.Trim().ToLowerInvariant());
                    }
                }
            }
            catch { }

            // Eğer hiç aktif yöntem yoksa, Payments tablosundan mevcut yöntemleri çek
            if (list.Count == 0)
            {
                try
                {
                    using var con = Database.OpenDb();
                    using var cmd = con.CreateCommand();
                    cmd.CommandText =
                        "SELECT DISTINCT Method FROM Payments " +
                        "WHERE Method IS NOT NULL AND TRIM(Method)<>'' ORDER BY Method";
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                    {
                        var s = r[0]?.ToString();
                        if (!string.IsNullOrWhiteSpace(s)) list.Add(s.Trim().ToLowerInvariant());
                    }
                }
                catch { }
            }

            if (list.Count == 0) list.Add("cash");

            var methods = list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            CboPayMethod.ItemsSource = methods;

            // DEFAULT: cash varsa onu seç, yoksa ilkini
            int cashIdx = methods.FindIndex(s => string.Equals(s, "cash", StringComparison.OrdinalIgnoreCase));
            CboPayMethod.SelectedIndex = cashIdx >= 0 ? cashIdx : (methods.Count > 0 ? 0 : -1);
        }

        private void LoadLists()
        {
            EnsureNotesColumns();

            _pays.Clear();
            foreach (var (id, amount, method, date) in Database.GetPaymentsWithMethod(_saleId))
            {
                string? note = null;
                try
                {
                    using var con = Database.OpenDb();
                    using var cmd = con.CreateCommand();
                    cmd.CommandText = "SELECT Note FROM Payments WHERE Id=@id";
                    cmd.Parameters.AddWithValue("@id", id);
                    var o = cmd.ExecuteScalar();
                    note = (o == null || o is DBNull) ? null : o.ToString();
                }
                catch { }

                _pays.Add(new PayRow { Id = id, Amount = amount, Method = method, Date = date, Note = note });
            }

            _dels.Clear();
            foreach (var (id, qty, date, saleItemId, productName) in Database.GetDeliveries(_saleId))
            {
                string? note = null;
                try
                {
                    using var con = Database.OpenDb();
                    using var cmd = con.CreateCommand();
                    cmd.CommandText = "SELECT Note FROM Deliveries WHERE Id=@id";
                    cmd.Parameters.AddWithValue("@id", id);
                    var o = cmd.ExecuteScalar();
                    note = (o == null || o is DBNull) ? null : o.ToString();
                }
                catch { }

                // Eski teslimatlar için (SaleItemId null) ProductName boş olabilir, "Genel Teslimat" göster
                var displayProductName = string.IsNullOrWhiteSpace(productName) && !saleItemId.HasValue 
                    ? "Genel Teslimat" 
                    : productName;
                _dels.Add(new DelRow { Id = id, Qty = qty, Date = date, Note = note, SaleItemId = saleItemId, ProductName = displayProductName });
            }

            // Sipariş detaylarını güncelle (ödeme ve teslimat değişikliklerinden sonra)
            LoadOrderDetails();
        }

        private void LoadOrderDetails()
        {
            if (_saleId <= 0) return;

            _orderDetails.Clear();

            // Sipariş ürünlerini yükle
            var items = Database.GetSaleItems(_saleId);
            var deliveries = _dels.Where(d => d.SaleItemId.HasValue).ToList();
            
            foreach (var item in items)
            {
                var suffix = string.Equals(item.Unit, "sqm", StringComparison.OrdinalIgnoreCase) ? "m²" : "x";
                var qtyDisplay = item.Quantity.ToString(CultureInfo.InvariantCulture) + suffix;

                // Bu ürün için teslim edilen miktarı hesapla
                var itemDeliveries = deliveries.Where(d => d.SaleItemId == item.Id).ToList();
                var deliveredQty = itemDeliveries.Sum(d => d.Qty);
                var remainingQty = item.Quantity - deliveredQty;
                
                var deliveredDisplay = deliveredQty.ToString(CultureInfo.InvariantCulture) + suffix;
                var remainingDisplay = remainingQty.ToString(CultureInfo.InvariantCulture) + suffix;

                // Teslimat özeti metnini oluştur ve arka plan rengini belirle
                string deliverySummaryText;
                Brush backgroundColor;
                if (remainingQty > 0)
                {
                    // Kalan var - sarı arka plan
                    deliverySummaryText = remainingDisplay + " kaldı";
                    backgroundColor = Brushes.Yellow;
                }
                else if (remainingQty < 0)
                {
                    // Fazla teslim edilmiş - kırmızı arka plan
                    var overDelivered = Math.Abs(remainingQty);
                    var overDeliveredDisplay = overDelivered.ToString(CultureInfo.InvariantCulture) + suffix;
                    deliverySummaryText = qtyDisplay + "'ten " + deliveredDisplay + " teslim edildi, " + overDeliveredDisplay + " fazla teslim edildi";
                    backgroundColor = Brushes.LightCoral;
                }
                else
                {
                    // Tamamı teslim edilmiş - normal (transparent)
                    deliverySummaryText = qtyDisplay + "'ten " + deliveredDisplay + " teslim edildi";
                    backgroundColor = Brushes.Transparent;
                }

                _orderDetails.Add(new OrderDetailRow
                {
                    ProductName = item.ProductName,
                    Quantity = item.Quantity,
                    Unit = item.Unit,
                    QuantityDisplay = qtyDisplay,
                    Price = item.Price,
                    TotalAmount = item.TotalAmount,
                    DeliveredQuantity = deliveredQty,
                    DeliveredQuantityDisplay = deliveredDisplay,
                    RemainingQuantity = remainingQty,
                    RemainingQuantityDisplay = remainingDisplay,
                    DeliverySummaryText = deliverySummaryText,
                    BackgroundColor = backgroundColor,
                    SaleItemId = item.Id
                });
            }

            // Sipariş bilgilerini yükle
            var saleInfo = Database.GetSaleInfo(_saleId);
            if (saleInfo.HasValue)
            {
                if (TxtOrderReceiptNo != null)
                    TxtOrderReceiptNo.Text = saleInfo.Value.ReceiptNo;
                if (TxtOrderCustomer != null)
                    TxtOrderCustomer.Text = saleInfo.Value.CustomerName;
                if (TxtOrderPhone != null)
                    TxtOrderPhone.Text = saleInfo.Value.Phone;
                if (TxtOrderDate != null)
                    TxtOrderDate.Text = saleInfo.Value.OrderDate;
                if (TxtOrderTotal != null)
                    TxtOrderTotal.Text = saleInfo.Value.TotalAmount.ToString("N2", CultureInfo.InvariantCulture);
                if (TxtOrderNote != null)
                    TxtOrderNote.Text = string.IsNullOrWhiteSpace(saleInfo.Value.Note) ? "-" : saleInfo.Value.Note;
            }

            // Ödeme toplamlarını hesapla
            double totalPaid = _pays.Sum(p => p.Amount);
            double totalAmount = saleInfo?.TotalAmount ?? 0;
            double remainingBalance = totalAmount - totalPaid;

            if (TxtTotalPaid != null)
                TxtTotalPaid.Text = totalPaid.ToString("N2", CultureInfo.InvariantCulture);
            if (TxtRemainingPayment != null)
                TxtRemainingPayment.Text = remainingBalance.ToString("N2", CultureInfo.InvariantCulture);

            // Teslimat özetini güncelle (tüm ürünler - kalan, tamamlanan veya fazla teslim edilen)
            _remainingDeliveries.Clear();
            foreach (var detail in _orderDetails)
            {
                // Teslim edilmiş veya kalan veya fazla teslim edilmiş ürünleri göster
                if (detail.DeliveredQuantity > 0 || detail.RemainingQuantity != 0)
                {
                    _remainingDeliveries.Add(detail);
                }
            }
        }

        /// <summary>
        /// Fazla teslim edilen ürünleri kontrol eder ve bilgilerini döndürür.
        /// </summary>
        /// <returns>Fazla teslim edilen ürünlerin listesi (ürün adı ve fazla miktar bilgisi ile)</returns>
        private List<(string ProductName, double OverDeliveredQty, string OverDeliveredDisplay)> CheckForOverDelivery()
        {
            var overDeliveredProducts = new List<(string ProductName, double OverDeliveredQty, string OverDeliveredDisplay)>();
            
            foreach (var detail in _orderDetails)
            {
                if (detail.RemainingQuantity < 0)
                {
                    var overDelivered = Math.Abs(detail.RemainingQuantity);
                    var suffix = string.Equals(detail.Unit, "sqm", StringComparison.OrdinalIgnoreCase) ? "m²" : "x";
                    var overDeliveredDisplay = overDelivered.ToString(CultureInfo.InvariantCulture) + suffix;
                    
                    overDeliveredProducts.Add((detail.ProductName, overDelivered, overDeliveredDisplay));
                }
            }
            
            return overDeliveredProducts;
        }

        // ---------- ÖDEME EKLE ----------
        private void AddPayment_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var s = (TxtPayment.Text ?? "").Trim();
                if (string.IsNullOrEmpty(s)) return;

                if (!double.TryParse(s.Replace(',', '.'),
                                     NumberStyles.Float,
                                     CultureInfo.InvariantCulture,
                                     out var amount) || amount <= 0)
                {
                    MessageBox.Show("Geçerli bir ödeme tutarı girin.", "Uyarı",
                                    MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var method = (CboPayMethod.SelectedItem?.ToString() ?? "cash").Trim().ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(method)) method = "cash";

                var date = DpPayDate.SelectedDate ?? DateTime.Today;

                Database.AddPaymentWithMethod(_saleId, amount, date, method);

                // Not: son eklenen ödemeye yaz
                if (!string.IsNullOrWhiteSpace(TxtPaymentNote.Text))
                {
                    using var con = Database.OpenDb();
                    using var cmd = con.CreateCommand();
                    cmd.CommandText = @"UPDATE Payments
                                        SET Note=@n
                                        WHERE Id=(SELECT Id FROM Payments WHERE SaleId=@sid ORDER BY Id DESC LIMIT 1)";
                    cmd.Parameters.AddWithValue("@n", TxtPaymentNote.Text.Trim());
                    cmd.Parameters.AddWithValue("@sid", _saleId);
                    cmd.ExecuteNonQuery();
                }

                // reset — varsayılanı "cash" yap
                TxtPayment.Text = "";
                DpPayDate.SelectedDate = DateTime.Today;

                if (CboPayMethod.Items.Count > 0)
                {
                    var items = CboPayMethod.Items.Cast<object>()
                                  .Select(o => o?.ToString() ?? "")
                                  .ToList();
                    int cashIdx = items.FindIndex(s => string.Equals(s, "cash", StringComparison.OrdinalIgnoreCase));
                    CboPayMethod.SelectedIndex = cashIdx >= 0 ? cashIdx : 0;
                }

                LoadLists();
                RaiseChanged();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ödeme eklenemedi:\n" + ex.Message, "Hata",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeletePayment_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (GridPayments.SelectedItem is not PayRow row) return;
                if (MessageBox.Show("Ödemeyi silmek istiyor musunuz?", "Sil",
                                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

                Database.DeletePayment(row.Id);
                LoadLists();
                RaiseChanged();
            }
            catch { }
        }

        private void UpdatePaymentNoteViewFromSelection()
        {
            try
            {
                if (GridPayments.SelectedItem is not PayRow row) return;
                if (TxtPaymentNote == null) return;

                using var con = Database.OpenDb();
                using var cmd = con.CreateCommand();
                cmd.CommandText = "SELECT Note FROM Payments WHERE Id=@id";
                cmd.Parameters.AddWithValue("@id", row.Id);
                var o = cmd.ExecuteScalar();
                TxtPaymentNote.Text = (o == null || o is DBNull) ? "" : o.ToString();
            }
            catch { }
        }

        // ---------- TESLİMAT EKLE ----------
        private void AddDelivery_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var s = (TxtDelivery.Text ?? "").Trim();
                if (string.IsNullOrEmpty(s)) return;

                if (!double.TryParse(s.Replace(',', '.'),
                                     NumberStyles.Float,
                                     CultureInfo.InvariantCulture,
                                     out var qty) || qty <= 0)
                {
                    MessageBox.Show("Geçerli bir miktar girin.", "Uyarı",
                                    MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Ürün seçimi kontrolü - zorunlu
                int? saleItemId = null;
                
                if (CboDeliveryProduct == null)
                {
                    MessageBox.Show("Ürün seçimi yapılamadı. Lütfen sayfayı yenileyin.", "Hata",
                                    MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // Önce SelectedItem kontrolü (en güvenilir)
                if (CboDeliveryProduct.SelectedItem is Database.SaleItemRow selectedItem)
                {
                    saleItemId = selectedItem.Id;
                }
                // SelectedValue kontrolü (ikinci seçenek)
                else if (CboDeliveryProduct.SelectedValue != null)
                {
                    if (CboDeliveryProduct.SelectedValue is int intValue)
                    {
                        saleItemId = intValue;
                    }
                    else if (int.TryParse(CboDeliveryProduct.SelectedValue.ToString(), out var parsedId))
                    {
                        saleItemId = parsedId;
                    }
                }
                // SelectedIndex kontrolü (üçüncü seçenek)
                else if (CboDeliveryProduct.SelectedIndex >= 0 && CboDeliveryProduct.Items.Count > 0)
                {
                    if (CboDeliveryProduct.Items[CboDeliveryProduct.SelectedIndex] is Database.SaleItemRow indexedItem)
                    {
                        saleItemId = indexedItem.Id;
                    }
                }

                // Ürün seçilmediyse uyarı göster ve işlemi durdur
                if (!saleItemId.HasValue)
                {
                    MessageBox.Show("Lütfen teslimat yapılacak ürünü seçin.", "Ürün Seçimi Gerekli",
                                    MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var date = DpDelivDate.SelectedDate ?? DateTime.Today;

                Database.AddDelivery(_saleId, qty, date, saleItemId);

                // Not: son eklenen teslimata yaz
                if (!string.IsNullOrWhiteSpace(TxtDeliveryNote.Text))
                {
                    using var con = Database.OpenDb();
                    using var cmd = con.CreateCommand();
                    cmd.CommandText = @"UPDATE Deliveries
                                        SET Note=@n
                                        WHERE Id=(SELECT Id FROM Deliveries WHERE SaleId=@sid ORDER BY Id DESC LIMIT 1)";
                    cmd.Parameters.AddWithValue("@n", TxtDeliveryNote.Text.Trim());
                    cmd.Parameters.AddWithValue("@sid", _saleId);
                    cmd.ExecuteNonQuery();
                }

                // reset
                TxtDelivery.Text = "";
                DpDelivDate.SelectedDate = DateTime.Today;
                if (CboDeliveryProduct != null)
                    CboDeliveryProduct.SelectedItem = null;

                LoadLists();
                RaiseChanged();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Teslimat eklenemedi:\n" + ex.Message, "Hata",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteDelivery_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (GridDeliveries.SelectedItem is not DelRow row) return;
                if (MessageBox.Show("Teslimatı silmek istiyor musunuz?", "Sil",
                                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

                Database.DeleteDelivery(row.Id);
                LoadLists();
                RaiseChanged();
            }
            catch { }
        }

        private void UpdateDeliveryNoteViewFromSelection()
        {
            try
            {
                if (GridDeliveries.SelectedItem is not DelRow row) return;
                if (TxtDeliveryNote == null) return;

                using var con = Database.OpenDb();
                using var cmd = con.CreateCommand();
                cmd.CommandText = "SELECT Note FROM Deliveries WHERE Id=@id";
                cmd.Parameters.AddWithValue("@id", row.Id);
                var o = cmd.ExecuteScalar();
                TxtDeliveryNote.Text = (o == null || o is DBNull) ? "" : o.ToString();
            }
            catch { }
        }

        // ---------- ŞEMA GÜVENCESİ ----------
        private void EnsureNotesColumns()
        {
            try
            {
                using var con = Database.OpenDb();
                using var cmd = con.CreateCommand();
                cmd.CommandText = "ALTER TABLE Payments ADD COLUMN Note TEXT";
                try { cmd.ExecuteNonQuery(); } catch { }
                cmd.CommandText = "ALTER TABLE Deliveries ADD COLUMN Note TEXT";
                try { cmd.ExecuteNonQuery(); } catch { }
            }
            catch { }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

private static long ToInt64Safe(object? v)
{
    if (v is null || v is System.DBNull) return 0L;
    if (v is long l) return l;
    if (v is int i) return i;
    if (v is short s) return s;
    if (v is byte b) return b;
    if (v is string str && long.TryParse(str, out var lv)) return lv;
    try { return System.Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture); }
    catch { return 0L; }
}

private static int ToIntSafe(object? v)
{
    if (v is null || v is System.DBNull) return -1;
    if (v is int i) return i;
    if (v is long l) return (int)l;
    if (v is string s && int.TryParse(s, out var iv)) return iv;
    try { return System.Convert.ToInt32(v); } catch { return -1; }
}

private System.Data.SQLite.SQLiteConnection OpenLocalDb()
{
    var dbPath = System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "MyuSales.db");
    var connStr = $"Data Source={dbPath};Version=3;";
    var con = new System.Data.SQLite.SQLiteConnection(connStr);
    con.Open();
    return con;
}

private bool VerifyDeletePassword()
{
    var win = new System.Windows.Window
    {
        Title = "Parola Doğrulama",
        Width = 420,
        Height = 320,
        WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
        ResizeMode = System.Windows.ResizeMode.NoResize,
        Owner = this,
        Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FFF9FAFB"))
    };

    // Ana border (modern görünüm için)
    var border = new System.Windows.Controls.Border
    {
        Margin = new System.Windows.Thickness(12),
        Padding = new System.Windows.Thickness(16),
        CornerRadius = new System.Windows.CornerRadius(10),
        Background = System.Windows.Media.Brushes.White,
        BorderBrush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E5E7EB")),
        BorderThickness = new System.Windows.Thickness(1)
    };

    var grid = new System.Windows.Controls.Grid();
    grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new System.Windows.GridLength(1, System.Windows.GridUnitType.Auto) });
    grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new System.Windows.GridLength(1, System.Windows.GridUnitType.Auto) });
    grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new System.Windows.GridLength(1, System.Windows.GridUnitType.Auto) });

    // Başlık
    var title = new System.Windows.Controls.TextBlock
    {
        Text = "Parola Doğrulama",
        FontSize = 18,
        FontWeight = System.Windows.FontWeights.Bold
    };
    System.Windows.Controls.Grid.SetRow(title, 0);

    // Form alanları
    var formPanel = new System.Windows.Controls.StackPanel
    {
        Orientation = System.Windows.Controls.Orientation.Vertical,
        Margin = new System.Windows.Thickness(0, 16, 0, 0),
        VerticalAlignment = System.Windows.VerticalAlignment.Top
    };
    System.Windows.Controls.Grid.SetRow(formPanel, 1);

    var lblU = new System.Windows.Controls.TextBlock { Text = "Kullanıcı adı:", Margin = new System.Windows.Thickness(0, 0, 0, 4) };
    var tbUser = new System.Windows.Controls.TextBox { Height = 32, Margin = new System.Windows.Thickness(0, 0, 0, 12) };

    var lblP = new System.Windows.Controls.TextBlock { Text = "Parola:", Margin = new System.Windows.Thickness(0, 0, 0, 4) };
    var pb = new System.Windows.Controls.PasswordBox { Height = 32, Margin = new System.Windows.Thickness(0, 0, 0, 8) };

    formPanel.Children.Add(lblU);
    formPanel.Children.Add(tbUser);
    formPanel.Children.Add(lblP);
    formPanel.Children.Add(pb);

    // Butonlar
    var buttonGrid = new System.Windows.Controls.Grid { Margin = new System.Windows.Thickness(0, 16, 0, 0) };
    buttonGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
    buttonGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(120) });
    buttonGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(120) });
    System.Windows.Controls.Grid.SetRow(buttonGrid, 2);

    var cancel = new System.Windows.Controls.Button
    {
        Content = "İptal",
        Height = 36,
        Margin = new System.Windows.Thickness(0, 0, 8, 0),
        IsCancel = true
    };
    System.Windows.Controls.Grid.SetColumn(cancel, 1);

    var ok = new System.Windows.Controls.Button
    {
        Content = "Tamam",
        Height = 36,
        IsDefault = true
    };
    System.Windows.Controls.Grid.SetColumn(ok, 2);

    buttonGrid.Children.Add(cancel);
    buttonGrid.Children.Add(ok);

    grid.Children.Add(title);
    grid.Children.Add(formPanel);
    grid.Children.Add(buttonGrid);

    border.Child = grid;
    win.Content = border;

    bool? confirmed = null;
    ok.Click += (s, e) => { confirmed = true; win.Close(); };
    cancel.Click += (s, e) => { confirmed = false; win.Close(); };
    
    // Enter tuşu ile parola alanına geçiş
    tbUser.KeyDown += (s, e) =>
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            pb.Focus();
            e.Handled = true;
        }
    };
    
    // Parola alanında Enter ile onay
    pb.KeyDown += (s, e) =>
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            confirmed = true;
            win.Close();
            e.Handled = true;
        }
    };
    
    win.Loaded += (s, e) => { tbUser.Focus(); };
    win.ShowDialog();
    if (confirmed != true) return false;

    var username = (tbUser.Text ?? string.Empty).Trim();
    var password = pb.Password ?? string.Empty;
    if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password)) return false;

    try { return MyuSales.Data.Users.ValidateLogin(username, password); }
    catch { return false; }
}

private int TryGetSaleId()
{
    foreach (var nm in new string[] { "SaleId", "_saleId", "Id" })
    {
        var f = this.GetType().GetField(nm, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (f != null) { var iv = ToIntSafe(f.GetValue(this)); if (iv > 0) return iv; }
        var p = this.GetType().GetProperty(nm, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (p != null) { var iv = ToIntSafe(p.GetValue(this, null)); if (iv > 0) return iv; }
    }
    var dc = this.DataContext;
    if (dc != null)
    {
        var pt = dc.GetType();
        foreach (var nm in new string[] { "SaleId", "Id" })
        {
            var p = pt.GetProperty(nm);
            if (p != null) { var iv = ToIntSafe(p.GetValue(dc, null)); if (iv > 0) return iv; }
        }
        var csProp = pt.GetProperty("CurrentSale");
        var cs = csProp != null ? csProp.GetValue(dc, null) : null;
        if (cs != null)
        {
            var pid = cs.GetType().GetProperty("Id");
            var pv = pid != null ? pid.GetValue(cs, null) : null;
            var iv = ToIntSafe(pv);
            if (iv > 0) return iv;
        }
    }
    return -1;
}

private bool HardDeleteInline(int saleId, out string reason)
{
    reason = string.Empty;
    try
    {
        using var con = OpenLocalDb();
        using var tx = con.BeginTransaction();
        using (var cmd = new System.Data.SQLite.SQLiteCommand("DELETE FROM Payments WHERE SaleId=@id;", con))
        { cmd.Parameters.AddWithValue("@id", saleId); cmd.ExecuteNonQuery(); }
        using (var cmd = new System.Data.SQLite.SQLiteCommand("DELETE FROM Deliveries WHERE SaleId=@id;", con))
        { cmd.Parameters.AddWithValue("@id", saleId); cmd.ExecuteNonQuery(); }
        long customerId = 0;
        using (var cmd = new System.Data.SQLite.SQLiteCommand("SELECT IFNULL(CustomerId,0) FROM Sales WHERE Id=@id;", con))
        {
            cmd.Parameters.AddWithValue("@id", saleId);
            customerId = ToInt64Safe(cmd.ExecuteScalar());
        }
        using (var del = new System.Data.SQLite.SQLiteCommand("DELETE FROM Sales WHERE Id=@id;", con))
        {
            del.Parameters.AddWithValue("@id", saleId);
            var rows = del.ExecuteNonQuery();
            if (rows != 1){ tx.Rollback(); reason="Satış bulunamadı."; return false; }
        }
        // Müşteri silinmemeli, sadece sipariş silinmeli
        // if (customerId>0)
        // {
        //     using var cmd = new System.Data.SQLite.SQLiteCommand("DELETE FROM Customers WHERE Id=@cid;", con);
        //     cmd.Parameters.AddWithValue("@cid", customerId);
        //     cmd.ExecuteNonQuery();
        // }
        tx.Commit();
        return true;
    }
    catch (System.Exception ex)
    {
        reason = "Silme hatası: " + ex.Message;
        return false;
    }
}

private void DeleteSaleFromDialog_Click(object sender, System.Windows.RoutedEventArgs e)
{
    int saleId = TryGetSaleId();
    if (saleId <= 0) { System.Windows.MessageBox.Show("Satış ID bulunamadı."); return; }

    var r1 = System.Windows.MessageBox.Show("Bu satışı silmek istediğine emin misin?", "Onay 1/2",
                 System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
    if (r1 != System.Windows.MessageBoxResult.Yes) return;

    var r2 = System.Windows.MessageBox.Show("DİKKAT: Bu satışa ait ÖDEMELER ve TESLİMATLAR da SİLİNECEK!\n(Müşteri bilgisi korunacaktır)\nDevam edilsin mi?",
                 "Onay 2/2", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
    if (r2 != System.Windows.MessageBoxResult.Yes) return;

    if (!VerifyDeletePassword())
    {
        System.Windows.MessageBox.Show("Parola doğrulanamadı. Silme iptal edildi.", "Yetkisiz",
                                       System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        return;
    }

    string reason;
    bool ok = HardDeleteInline(saleId, out reason);

    if (ok) { this.DialogResult = true; this.Close(); }
    else    { System.Windows.MessageBox.Show(reason, "Silinemedi", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning); }
}

private void EditSale_Click(object sender, System.Windows.RoutedEventArgs e)
{
    var win = new AddOrderWindow(_saleId) { Owner = this };
    if (win.ShowDialog() == true)
    {
        // Sipariş güncellendi, verileri yenile
        LoadLists();
        RaiseChanged();
    }
}

#nullable restore
}
}
