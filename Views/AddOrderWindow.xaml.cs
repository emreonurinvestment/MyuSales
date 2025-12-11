using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MyuSales.Data;

namespace MyuSales.Views
{
    public class ProductItem
    {
        public Database.ProductRow Product { get; set; } = null!;
        public string ProductName { get; set; } = "";
        public double Quantity { get; set; }
        public string QuantityDisplay { get; set; } = "";
        public double TotalAmount { get; set; }
        public string Unit { get; set; } = "";
        public double? UnitPerSqm { get; set; }
    }

    public partial class AddOrderWindow : Window
    {
        private bool _formattingQty;
        private bool _formattingPhone;
        private ObservableCollection<ProductItem> _productItems = new ObservableCollection<ProductItem>();
        private ObservableCollection<Database.CustomerRow> _customers = new ObservableCollection<Database.CustomerRow>();
        private bool _isEditMode = false;
        private int? _editingSaleId = null;

        public AddOrderWindow() : this(null)
        {
        }

        public AddOrderWindow(int? saleId)
        {
            InitializeComponent();
            _editingSaleId = saleId;
            _isEditMode = saleId.HasValue;

            if (_isEditMode)
            {
                Title = "Sipariş Düzenle";
                TxtTitle.Text = "✏️ Sipariş Düzenle";
            }

            DpDate.SelectedDate = DateTime.Today;

            // Ürünleri yükle
            CmbProduct.ItemsSource = Database.GetProducts(null, false);
            CmbProduct.DisplayMemberPath = "Name";
            CmbProduct.SelectedValuePath = "Name";

            // Ürün listesi
            DgProducts.ItemsSource = _productItems;

            // Müşterileri yükle
            LoadCustomers();
            
            // Varsayılan sekme: Kayıtlı müşteri varsa o, yoksa yeni müşteri
            if (_customers.Count > 0)
            {
                CustomerTabs.SelectedItem = TabRegistered;
            }
            else
            {
                CustomerTabs.SelectedItem = TabNew;
            }

            // Olaylar
            CmbProduct.SelectionChanged += (_, __) => ReformatQtyForCurrentProduct();

            // Telefon giriş kısıtları ve formatlama
            TxtNewPhone.PreviewTextInput += TxtPhone_PreviewTextInput;
            TxtNewPhone.PreviewKeyDown += TxtPhone_PreviewKeyDown;
            TxtNewPhone.TextChanged += TxtPhone_TextChanged;
            TxtNewPhone.GotFocus += TxtPhone_GotFocus;
            DataObject.AddPastingHandler(TxtNewPhone, TxtPhone_OnPaste);

            // Düzenleme modunda verileri yükle
            if (_isEditMode && _editingSaleId.HasValue)
            {
                LoadSaleData(_editingSaleId.Value);
            }
        }

        private void LoadCustomers(string? search = null)
        {
            _customers.Clear();
            var customers = Database.GetCustomers(search);
            foreach (var c in customers)
            {
                _customers.Add(c);
            }
            CmbCustomer.ItemsSource = _customers;
            CmbCustomer.DisplayMemberPath = "DisplayName";
            CmbCustomer.SelectedValuePath = "Id";
        }

        private void TxtCustomerSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            LoadCustomers(TxtCustomerSearch.Text);
        }

        private void CmbCustomer_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbCustomer.SelectedItem is Database.CustomerRow customer)
            {
                // Customer selected, can proceed
                // Düzenleme butonunu göster
                BtnEditCustomer.Visibility = Visibility.Visible;
            }
            else
            {
                // Müşteri seçilmedi, düzenleme butonunu gizle
                BtnEditCustomer.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnEditCustomer_Click(object sender, RoutedEventArgs e)
        {
            if (!(CmbCustomer.SelectedItem is Database.CustomerRow customer))
            {
                MessageBox.Show("Lütfen bir müşteri seçiniz.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Müşteri düzenleme dialogu
            var editWindow = new Window
            {
                Title = "Müşteri Düzenle",
                Width = 400,
                Height = 300,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize
            };

            var grid = new Grid { Margin = new Thickness(12) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var lblName = new TextBlock { Text = "Müşteri Adı:", Margin = new Thickness(0, 0, 0, 4) };
            var txtName = new TextBox { Text = customer.Name, Margin = new Thickness(0, 0, 0, 8) };
            Grid.SetRow(lblName, 0);
            Grid.SetRow(txtName, 1);

            var lblPhone = new TextBlock { Text = "Telefon:", Margin = new Thickness(0, 0, 0, 4) };
            var txtPhone = new TextBox { Text = Database.FormatPhoneNumber(customer.Phone ?? ""), Margin = new Thickness(0, 0, 0, 8) };
            Grid.SetRow(lblPhone, 2);
            Grid.SetRow(txtPhone, 3);
            
            // Telefon formatlama event handler'larını ekle
            txtPhone.PreviewTextInput += TxtPhone_PreviewTextInput;
            txtPhone.PreviewKeyDown += TxtPhone_PreviewKeyDown;
            txtPhone.TextChanged += TxtPhone_TextChanged;
            txtPhone.GotFocus += TxtPhone_GotFocus;
            DataObject.AddPastingHandler(txtPhone, TxtPhone_OnPaste);

            var lblAddress = new TextBlock { Text = "Adres:", Margin = new Thickness(0, 0, 0, 4) };
            var txtAddress = new TextBox { Text = customer.Address ?? "", Margin = new Thickness(0, 0, 0, 8), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 50 };
            Grid.SetRow(lblAddress, 4);
            Grid.SetRow(txtAddress, 5);

            var btnPanel = new StackPanel 
            { 
                Orientation = Orientation.Horizontal, 
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 8, 0, 0)
            };
            var btnSave = new Button { Content = "Kaydet", Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(12, 6, 12, 6) };
            var btnCancel = new Button { Content = "İptal", Padding = new Thickness(12, 6, 12, 6) };
            btnPanel.Children.Add(btnSave);
            btnPanel.Children.Add(btnCancel);
            Grid.SetRow(btnPanel, 6);

            grid.Children.Add(lblName);
            grid.Children.Add(txtName);
            grid.Children.Add(lblPhone);
            grid.Children.Add(txtPhone);
            grid.Children.Add(lblAddress);
            grid.Children.Add(txtAddress);
            grid.Children.Add(btnPanel);

            editWindow.Content = grid;

            btnSave.Click += (s, args) =>
            {
                var name = txtName.Text?.Trim();
                if (string.IsNullOrWhiteSpace(name))
                {
                    MessageBox.Show("Müşteri adı zorunludur.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var phone = Database.NormalizePhoneNumber(txtPhone.Text?.Trim());
                var address = txtAddress.Text?.Trim();
                try
                {
                    Database.UpdateCustomer(customer.Id, name, phone, address);
                    // Müşteri listesini yenile
                    LoadCustomers();
                    // Güncellenmiş müşteriyi seç
                    CmbCustomer.SelectedItem = _customers.FirstOrDefault(c => c.Id == customer.Id);
                    editWindow.DialogResult = true;
                    editWindow.Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Müşteri güncellenirken hata oluştu:\n{ex.Message}", "Hata", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };

            btnCancel.Click += (s, args) =>
            {
                editWindow.DialogResult = false;
                editWindow.Close();
            };

            editWindow.ShowDialog();
        }

        private void LoadSaleData(int saleId)
        {
            try
            {
                // Sipariş bilgilerini al
                var saleInfo = Database.GetSaleInfo(saleId);
                if (saleInfo == null)
                {
                    MessageBox.Show("Sipariş bulunamadı.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                    Close();
                    return;
                }

                // Receipt No ve tarih
                TxtReceipt.Text = saleInfo.Value.ReceiptNo;
                if (DateTime.TryParseExact(saleInfo.Value.OrderDate, "yyyy-MM-dd", 
                    System.Globalization.CultureInfo.InvariantCulture, 
                    System.Globalization.DateTimeStyles.None, out var orderDate))
                {
                    DpDate.SelectedDate = orderDate;
                }

                // Not
                TxtNote.Text = saleInfo.Value.Note;

                // Müşteri bilgilerini yükle
                var customers = Database.GetCustomers(null);
                var customer = customers.FirstOrDefault(c => 
                    c.Name.Equals(saleInfo.Value.CustomerName, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrEmpty(saleInfo.Value.Phone) || 
                     Database.NormalizePhoneNumber(c.Phone ?? "") == Database.NormalizePhoneNumber(saleInfo.Value.Phone)));

                if (customer != null)
                {
                    // Kayıtlı müşteri sekmesine geç
                    CustomerTabs.SelectedItem = TabRegistered;
                    LoadCustomers();
                    CmbCustomer.SelectedItem = _customers.FirstOrDefault(c => c.Id == customer.Id);
                }
                else
                {
                    // Yeni müşteri sekmesine geç ve bilgileri doldur
                    CustomerTabs.SelectedItem = TabNew;
                    TxtNewCustomer.Text = saleInfo.Value.CustomerName;
                    TxtNewPhone.Text = saleInfo.Value.Phone;
                }

                // Ürün listesini yükle
                var saleItems = Database.GetSaleItems(saleId);
                _productItems.Clear();
                foreach (var item in saleItems)
                {
                    var product = Database.GetProducts(null, false).FirstOrDefault(p => 
                        p.Name.Equals(item.ProductName, StringComparison.OrdinalIgnoreCase));
                    
                    var suffix = string.Equals(item.Unit, "sqm", StringComparison.OrdinalIgnoreCase) ? "m²" : "x";
                    var qtyDisplay = item.Quantity.ToString(CultureInfo.InvariantCulture) + suffix;

                    var productItem = new ProductItem
                    {
                        Product = product ?? new Database.ProductRow { Name = item.ProductName, DefaultUnit = item.Unit },
                        ProductName = item.ProductName,
                        Quantity = item.Quantity,
                        QuantityDisplay = qtyDisplay,
                        TotalAmount = item.TotalAmount,
                        Unit = item.Unit,
                        UnitPerSqm = item.UnitPerSqm
                    };
                    _productItems.Add(productItem);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Sipariş bilgileri yüklenirken hata oluştu:\n{ex.Message}", "Hata", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        private Database.ProductRow? SelectedProduct => CmbProduct.SelectedItem as Database.ProductRow;

        private string CurrentSuffix
            => (SelectedProduct != null && string.Equals(SelectedProduct.DefaultUnit, "sqm", StringComparison.OrdinalIgnoreCase))
               ? "m²" : "x";

        private static string ExtractNumeric(string s, out bool hadDecimal)
        {
            hadDecimal = false;
            if (string.IsNullOrWhiteSpace(s)) return "";

            // virgülü noktaya çevir, boşluk/sonekleri at
            s = s.Trim().Replace(",", ".");
            // sadece rakam ve 1 adet '.' kalsın
            var sb = new StringBuilder();
            foreach (var ch in s)
            {
                if (char.IsDigit(ch)) { sb.Append(ch); continue; }
                if (ch == '.' && !hadDecimal) { sb.Append('.'); hadDecimal = true; continue; }
            }
            return sb.ToString();
        }

        private void TxtQty_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formattingQty) return;
            _formattingQty = true;

            try
            {
                var suffix = CurrentSuffix;

                // Mevcut metinden rakamsal kısmı çek
                var raw = TxtQty.Text ?? "";
                var numStr = ExtractNumeric(raw, out var _);

                if (string.IsNullOrEmpty(numStr))
                {
                    TxtQty.Text = "";
                    _formattingQty = false;
                    return;
                }

                // Baştaki sıfırları sadeleştir (örn. 00012 -> 12)
                if (numStr.StartsWith("0") && !numStr.StartsWith("0.") && numStr.Length > 1)
                {
                    numStr = Regex.Replace(numStr, @"^0+(?!\.)", "");
                    if (numStr == "") numStr = "0";
                }

                // Format: "<sayi><suffix>"  örn: "10m²" veya "1000x"
                var formatted = numStr + suffix;
                TxtQty.Text = formatted;

                // Caret'i daima suffix'ten önce tut
                var desired = Math.Min(numStr.Length, formatted.Length - suffix.Length);
                TxtQty.CaretIndex = desired;
            }
            finally
            {
                _formattingQty = false;
            }
        }

        private void ReformatQtyForCurrentProduct()
        {
            // Ürün değişince mevcut değeri yeni suffix ile yeniden yaz
            if (string.IsNullOrEmpty(TxtQty.Text)) return;
            TxtQty_TextChanged(TxtQty, new TextChangedEventArgs(TextBox.TextChangedEvent, UndoAction.None));
        }

        private bool TryParseQty(out double qty)
        {
            qty = 0;
            var s = TxtQty.Text ?? "";
            // Sondaki "m²"/"x" gibi harfleri tamamen temizle
            s = s.Replace("m²", "", StringComparison.OrdinalIgnoreCase)
                 .Replace("m2", "", StringComparison.OrdinalIgnoreCase)
                 .Replace("x", "", StringComparison.OrdinalIgnoreCase)
                 .Trim();
            s = s.Replace(",", "."); // olası virgül
            return double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out qty) && qty > 0;
        }

        private void BtnAddProduct_Click(object sender, RoutedEventArgs e)
        {
            // This button is for adding product to the list
            // The actual add logic is in BtnAddToGrid_Click
        }

        private void BtnAddToGrid_Click(object sender, RoutedEventArgs e)
        {
            if (!(SelectedProduct is Database.ProductRow p))
            { MessageBox.Show("Ürün seçiniz."); return; }

            if (!TryParseQty(out var qty))
            { MessageBox.Show("Miktar geçersiz."); return; }

            if (!double.TryParse((TxtTotal.Text ?? "").Trim().Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out var total) || total < 0)
            { MessageBox.Show("Toplam Tutar geçersiz."); return; }

            double? ups = string.Equals(p.DefaultUnit, "sqm", StringComparison.OrdinalIgnoreCase)
                          ? p.DefaultUnitPerSqm
                          : (double?)null;

            var suffix = string.Equals(p.DefaultUnit, "sqm", StringComparison.OrdinalIgnoreCase) ? "m²" : "x";
            var qtyDisplay = qty.ToString(CultureInfo.InvariantCulture) + suffix;

            _productItems.Add(new ProductItem
            {
                Product = p,
                ProductName = p.Name,
                Quantity = qty,
                QuantityDisplay = qtyDisplay,
                TotalAmount = total,
                Unit = p.DefaultUnit,
                UnitPerSqm = ups
            });

            // Clear input fields
            CmbProduct.SelectedItem = null;
            TxtQty.Text = "";
            TxtTotal.Text = "";
        }

        private void BtnRemoveProduct_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is ProductItem item)
            {
                _productItems.Remove(item);
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            // Get customer
            int customerId;
            string customerName;
            string? phone = null;

            if (CustomerTabs.SelectedItem == TabRegistered)
            {
                if (!(CmbCustomer.SelectedItem is Database.CustomerRow customer))
                {
                    MessageBox.Show("Kayıtlı müşteri seçiniz veya 'Yeni Müşteri' sekmesine geçiniz.");
                    return;
                }
                customerId = customer.Id;
                customerName = customer.Name;
                phone = customer.Phone;
            }
            else
            {
                customerName = (TxtNewCustomer.Text ?? "").Trim();
                if (string.IsNullOrWhiteSpace(customerName))
                {
                    MessageBox.Show("Müşteri adı zorunlu.");
                    return;
                }
                phone = Database.NormalizePhoneNumber((TxtNewPhone.Text ?? "").Trim());
                customerId = Database.GetOrCreateCustomerId(customerName, phone, null);
            }

            if (_productItems.Count == 0)
            {
                MessageBox.Show("Siparişi kaydetmek için en az bir ürün eklemeniz gerekmektedir.", "Ürün Gerekli", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var receipt = (TxtReceipt.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(receipt))
            {
                MessageBox.Show("Receipt No zorunlu.");
                return;
            }

            var date = DpDate.SelectedDate ?? DateTime.Today;

            // Convert ProductItems to SaleItemData
            var items = _productItems.Select(pi => new Database.SaleItemData
            {
                ProductName = pi.ProductName,
                Unit = pi.Unit,
                UnitPerSqm = pi.UnitPerSqm,
                Quantity = pi.Quantity,
                TotalAmount = pi.TotalAmount
            }).ToList();

            var note = (TxtNote.Text ?? "").Trim();

            try
            {
                if (_isEditMode && _editingSaleId.HasValue)
                {
                    // Düzenleme modu
                    Database.UpdateSaleWithItems(_editingSaleId.Value, customerId, receipt, date, items, note);
                    MessageBox.Show("Sipariş başarıyla güncellendi.", "Başarılı", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    // Yeni sipariş modu
                    Database.AddSaleWithItems(customerId, receipt, date, items, note);
                    MessageBox.Show("Sipariş başarıyla eklendi.", "Başarılı", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Sipariş kaydedilirken hata oluştu:\n{ex.Message}", "Hata", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        // ----------------- TELEFON: SADECE RAKAM + OTOMATIK FORMATLAMA -----------------

        private void TxtPhone_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            // Sadece rakam girişine izin ver
            if (e.Text.Length == 1)
            {
                char ch = e.Text[0];
                if (char.IsDigit(ch))
                {
                    e.Handled = false;
                    return;
                }
            }
            e.Handled = true; // diğer her şey yasak
        }

        private void TxtPhone_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var tb = (TextBox)sender;
            var text = tb.Text ?? "";
            var digits = new string(text.Where(char.IsDigit).ToArray());
            
            // Başta 0 varsa ve kullanıcı Backspace ile silmeye çalışıyorsa
            if (e.Key == Key.Back && tb.CaretIndex <= 1 && digits.Length > 0 && digits[0] == '0')
            {
                e.Handled = true;
                return;
            }
            
            // Başta 0 varsa ve kullanıcı Delete ile silmeye çalışıyorsa
            if (e.Key == Key.Delete && tb.CaretIndex == 0 && digits.Length > 0 && digits[0] == '0')
            {
                e.Handled = true;
                return;
            }
            
            // Silme/gezinti tuşları serbest
            switch (e.Key)
            {
                case Key.Back:
                case Key.Delete:
                case Key.Left:
                case Key.Right:
                case Key.Tab:
                case Key.Home:
                case Key.End:
                    e.Handled = false; break;
                default:
                    break;
            }
        }

        private void TxtPhone_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formattingPhone) return;
            _formattingPhone = true;

            try
            {
                var tb = (TextBox)sender;
                var text = tb.Text ?? "";
                
                // Sadece rakamları al
                var digits = new string(text.Where(char.IsDigit).ToArray());
                
                if (string.IsNullOrEmpty(digits))
                {
                    tb.Text = "0";
                    tb.CaretIndex = 1;
                    _formattingPhone = false;
                    return;
                }

                // Başta 0 yoksa ekle
                if (digits[0] != '0')
                {
                    digits = "0" + digits;
                }

                // 10 haneden fazla ise sınırla (0 dahil toplam 10 hane)
                if (digits.Length > 10)
                {
                    digits = digits.Substring(0, 10);
                }

                // Formatla: 0xxx xxx xxx
                string formatted;
                if (digits.Length <= 1)
                {
                    formatted = digits;
                }
                else if (digits.Length <= 4)
                {
                    formatted = digits[0] + digits.Substring(1);
                }
                else if (digits.Length <= 7)
                {
                    formatted = $"{digits[0]}{digits.Substring(1, 3)} {digits.Substring(4)}";
                }
                else
                {
                    formatted = $"{digits[0]}{digits.Substring(1, 3)} {digits.Substring(4, 3)} {digits.Substring(7)}";
                }

                // Caret pozisyonunu koru
                var caretPos = tb.CaretIndex;
                var oldText = tb.Text ?? "";
                tb.Text = formatted;
                
                // Caret pozisyonunu ayarla (formatlama sonrası)
                if (caretPos <= oldText.Length)
                {
                    // Formatlanmış metindeki karşılık gelen pozisyonu bul
                    var digitCount = 0;
                    var newCaretPos = 0;
                    for (int i = 0; i < oldText.Length && i < caretPos; i++)
                    {
                        if (char.IsDigit(oldText[i]))
                        {
                            digitCount++;
                            // Formatlanmış metinde bu rakamın pozisyonunu bul
                            if (digitCount <= 1)
                                newCaretPos = 1;
                            else if (digitCount <= 4)
                                newCaretPos = digitCount;
                            else if (digitCount <= 7)
                                newCaretPos = digitCount + 1; // Boşluk için +1
                            else
                                newCaretPos = digitCount + 2; // İki boşluk için +2
                        }
                    }
                    tb.CaretIndex = Math.Min(newCaretPos, formatted.Length);
                }
            }
            finally
            {
                _formattingPhone = false;
            }
        }

        private void TxtPhone_OnPaste(object sender, DataObjectPastingEventArgs e)
        {
            if (!e.DataObject.GetDataPresent(DataFormats.Text)) { e.CancelCommand(); return; }

            var pasted = (e.DataObject.GetData(DataFormats.Text) as string ?? "").Trim();
            
            // Sadece rakamları al
            var digits = new string(pasted.Where(char.IsDigit).ToArray());
            
            if (string.IsNullOrEmpty(digits))
            {
                e.CancelCommand();
                return;
            }

            // 10 haneden fazla ise sınırla (0 dahil toplam 10 hane)
            if (digits.Length > 10)
            {
                digits = digits.Substring(0, 10);
            }

            // Yapıştırma işlemini iptal et ve manuel olarak ekle
            e.CancelCommand();
            var tb = (TextBox)sender;
            var before = tb.Text.Substring(0, tb.SelectionStart);
            var after = tb.Text.Substring(tb.SelectionStart + tb.SelectionLength);
            var allDigits = new string((before + digits + after).Where(char.IsDigit).ToArray());
            
            if (allDigits.Length > 10)
            {
                allDigits = allDigits.Substring(0, 10);
            }

            // Başta 0 yoksa ekle
            if (allDigits.Length > 0 && allDigits[0] != '0')
            {
                allDigits = "0" + allDigits;
                if (allDigits.Length > 10)
                {
                    allDigits = allDigits.Substring(0, 10);
                }
            }
            else if (allDigits.Length == 0)
            {
                allDigits = "0";
            }

            // Formatla ve ata
            var formatted = Database.FormatPhoneNumber(allDigits);
            tb.Text = formatted;
            tb.CaretIndex = formatted.Length;
        }

        private void TxtPhone_GotFocus(object sender, RoutedEventArgs e)
        {
            var tb = (TextBox)sender;
            var text = tb.Text ?? "";
            var digits = new string(text.Where(char.IsDigit).ToArray());
            
            // Eğer boşsa veya 0 ile başlamıyorsa 0 ekle
            if (string.IsNullOrEmpty(digits) || (digits.Length > 0 && digits[0] != '0'))
            {
                if (string.IsNullOrEmpty(digits))
                {
                    tb.Text = "0";
                    tb.CaretIndex = 1;
                }
                else
                {
                    digits = "0" + digits;
                    if (digits.Length > 10)
                    {
                        digits = digits.Substring(0, 10);
                    }
                    var formatted = Database.FormatPhoneNumber(digits);
                    tb.Text = formatted;
                    tb.CaretIndex = formatted.Length;
                }
            }
        }
    }
}
